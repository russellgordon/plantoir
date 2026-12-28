import Foundation

/// Publishes the pages a teacher ticked in the links checklist (#379).
///
/// **One plan for the whole press** (the director's ruling F2): the ticked
/// pages go through `AssistPublishPlanner.planPublishing(exactly:dateMoves:)`
/// with the dates the offer gave, each ticked class through the assistant's
/// own `planPublishing(titles:files:)`, by FILE, so it brings its pages the way publishing it
/// by name would (`followingLinks.publishing`, `bothRoutesAgree`), and the
/// two are merged BEFORE anything is written — one write per page. Where a
/// page is both a row and brought by a ticked class, the class's date wins:
/// it comes with that class. `apply` runs with `repointsTheFrontPage: false`
/// (ruling F1): a class published because a link leads to it does not become
/// the front page's class.
///
/// **A class is published by TITLE** (`graph.page(titled:)`, which keys on
/// the file name), so two class pages sharing a name in two folders would
/// resolve to the first. None of the 39 payloads has one; recorded, not fixed
/// (implementation review, N9).
///
/// **Every row is checked again first.** The offer was worked out by a build
/// that may be minutes or a night old. A page that is now visible, or gone, is
/// dropped; if nothing is left, nothing is written.
///
/// **Only rows that GO are written** (#385, `linksChecklist.followingARow`):
/// a row reached only through other rows is published only when one of them
/// is, whatever its own tick — `LinksChecklistGate.going`.
@MainActor
enum LinksChecklistPublisher {

    // MARK: - Types

    /// What one press did — the counts the trail line carries.
    struct Outcome: Equatable {

        // MARK: - Stored properties

        var publishedPlaces: [String] = []
        var datedFromAClass: Int = 0
        var datedAsTheFirstClass: Int = 0
        var keptTheirDate: Int = 0
        var classesPublished: Int = 0
        var broughtByClasses: Int = 0
        var leftUnticked: Int = 0
        /// The places left unticked AND not written by this press — a row a
        /// ticked class brings is published, so it is not left hidden
        /// (implementation review, S1).
        var leftUntickedPlaces: [String] = []
        /// Rows whose own tick was on but that did not go, because nothing
        /// they come under went (#385) — left hidden, and NOT remembered as
        /// unticked, so they come back with that row next time.
        var leftWithTheirPage: Int = 0
        var leftWithTheirPagePlaces: [String] = []
        /// Titles of pages the writer declined (#186).
        var declined: [String] = []
        /// Rows dropped because they changed since the sheet showed them,
        /// each NAMED the way a sentence names a page (`LinksChecklistNaming`,
        /// quotes included) — `wording.pageChangedSince`.
        var changedSince: [String] = []
        /// Rows written ONLY because a ticked class brought them: their own
        /// tick was off, or on but nothing they come under went (#398). A row
        /// that went on its own tick is not counted, even when a class also
        /// brings it — so "I unticked it and it was published" can be read
        /// off the trail (plan review, S1).
        var cameWithAClass: Int = 0
    }

    /// What each class row of the sheet would bring if it were ticked (#398).
    struct ClassBrings: Equatable {

        // MARK: - Stored properties

        /// The ROWS each class would bring, by the class row's place, in the
        /// sheet's order — each row's own `place`, as the offer spells it.
        var rows: [String: [String]] = [:]
        /// How many pages each class would bring, rows or not — the class
        /// row's "brings N more" line.
        var counts: [String: Int] = [:]
    }

    enum Result: Equatable {
        case published(Outcome)
        case refused(String)
        /// A page could not be saved and every page was put back (#1068).
        case saveStopped(SaveThatStopped)
        /// The safety copy could not be saved, so nothing was changed
        /// (ruling 222.2).
        case backupStopped(BackupStopped)
        /// Only some of the pages were published, and they could not be put
        /// back (ruling 225.G2).
        case leftPartWay(ChangeLeftPartWay)
    }

    // MARK: - Stored properties

    /// Saves the safety copy Publish makes before it changes any page
    /// (#912 pm-8): the Section menu's copy, through the backup door. A test
    /// replaces it to refuse or hold the copy.
    static var copyMaker: @MainActor (Course, URL, BackupOccasion) async throws -> URL = { course, coursesDirectoryURL, occasion in
        return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
    }

    // MARK: - Computed properties

    /// What the press was asked to publish, as a message about it says.
    private static var theTickedPages: SaveThatStopped.WhatWasAsked {
        return SaveThatStopped.WhatWasAsked(what: SaveThatStopped.Wording.pagesYouTicked, isSeveral: true)
    }

    // MARK: - Functions

    /// A page's place in the course folder without `.md` — the name the offer
    /// uses. Compared composed, because a file name is bytes and the build may
    /// have read it in the other Unicode form (measured 2026-09-20).
    static func place(of url: URL, in course: Course) -> String {
        let full: String = url.standardizedFileURL.resolvingSymlinksInPath().path
        let root: String = course.directoryURL.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        var relative: String = full
        if full.hasPrefix(root) {
            relative = String(full.dropFirst(root.count))
        }
        if relative.lowercased().hasSuffix(".md") {
            relative = String(relative.dropLast(3))
        }
        return relative.precomposedStringWithCanonicalMapping
    }

    /// The section's pages by their place.
    static func pagesByPlace(_ graph: AssistSectionGraph, in course: Course) -> [String: AssistSectionPage] {
        var found: [String: AssistSectionPage] = [:]
        for page in graph.pages {
            found[place(of: page.fileURL, in: course)] = page
        }
        return found
    }

    /// The rows still worth offering when the sheet OPENS: the page is there
    /// and is not certainly visible already.
    ///
    /// And, since #385 (`followingARow.reRead`), what each row comes under is
    /// brought up to date: a row under a page made visible since is FREED (a
    /// page students can see now links it); a page gone since stops being a
    /// parent; and a row left with nothing it could go with is DROPPED, since
    /// it could only be published with nothing linking it — repeated until
    /// nothing more drops. Freeing happens here only, never at Publish
    /// (plan-review finding 2): a row the sheet showed locked stays unpublished.
    static func rowsStillOffered(
        _ offer: LinksChecklistOffer, pages: [String: AssistSectionPage]
    ) -> [LinksChecklistOffer.Row] {
        var present: [LinksChecklistOffer.Row] = []
        var madeVisible: Set<String> = []
        for row in offer.rows {
            guard let page = pages[row.place.precomposedStringWithCanonicalMapping] else {
                continue
            }
            if page.isVisibleToStudents && page.visibilityIsCertain {
                madeVisible.insert(row.place)
                continue
            }
            present.append(row)
        }
        var kept: [LinksChecklistOffer.Row] = []
        for row in present {
            var isFreed: Bool = false
            for parent in row.dependsOn where madeVisible.contains(parent) {
                isFreed = true
            }
            if isFreed {
                kept.append(row.withDependsOn([]))
            } else {
                kept.append(row)
            }
        }
        var somethingChanged: Bool = true
        while somethingChanged {
            somethingChanged = false
            var keptPlaces: Set<String> = []
            for row in kept {
                keptPlaces.insert(row.place)
            }
            var next: [LinksChecklistOffer.Row] = []
            for row in kept {
                if row.dependsOn.isEmpty {
                    next.append(row)
                    continue
                }
                var remaining: [String] = []
                for parent in row.dependsOn where keptPlaces.contains(parent) && parent != row.place {
                    remaining.append(parent)
                }
                if remaining.isEmpty {
                    somethingChanged = true
                    continue
                }
                if remaining.count != row.dependsOn.count {
                    somethingChanged = true
                }
                next.append(row.withDependsOn(remaining))
            }
            kept = next
        }
        return kept
    }

    /// What each class row would bring, worked out ONCE when the sheet opens
    /// (#398, `linksChecklist.comingWithAClass`).
    ///
    /// **The same planner Publish uses, called once for every class.** Every
    /// class row's FILE goes through `planPublishing(titles:files:)` together — the
    /// call `plan` makes for the ticked ones — and the pages it would change
    /// because they are linked are shared out among the classes by each
    /// class's own reach. That is exact: the reach of several classes is the
    /// union of each one's (the walk stops at every class and every starting
    /// page is seeded as seen), and whether a reached page would change is
    /// decided page by page (`appendChanges`), so a page is in the whole
    /// plan's share of one class exactly when that class's own plan would
    /// change it. One planner call rather than one per class, because each
    /// call reads every page in the reach and runs the writer over it
    /// (plan review, S6). Not a second walk deciding the same set: pages the
    /// writer would decline, and pages already visible, are left out here
    /// because they are left out there.
    ///
    /// Rows are matched in COMPOSED form, because a file name is bytes and
    /// the build may have read it in the other Unicode form (plan review, S2).
    static func whatEachClassBrings(
        rows: [LinksChecklistOffer.Row],
        graph: AssistSectionGraph,
        pages: [String: AssistSectionPage],
        classPages: [ClassPageSummary],
        forSection sectionNumber: Int,
        in course: Course
    ) -> ClassBrings {
        // By FILE, not title (#425's review, stack 1 item 1): a class sharing
        // its file name with another page must still be found.
        var classes: [(place: String, file: URL)] = []
        var files: [URL] = []
        for row in rows where row.group == .aClass {
            guard let page = pages[row.place.precomposedStringWithCanonicalMapping] else {
                continue
            }
            classes.append((place: row.place, file: page.fileURL))
            files.append(page.fileURL)
        }
        var brings: ClassBrings = ClassBrings()
        if classes.isEmpty {
            return brings
        }
        let whole: AssistPublishPlan = AssistPublishPlanner.planPublishing(
            titles: [], files: files, onOrAfter: nil, before: nil, graph: graph,
            classPages: classPages, forSection: sectionNumber, in: course
        )
        var broughtPaths: Set<String> = []
        for change in whole.changes where change.becauseLinked {
            broughtPaths.insert(change.page.fileURL.path)
        }
        for entry in classes {
            // By file, exactly as the planner finds a class (N9; by file since
            // #425's review).
            guard let start = graph.page(atFile: entry.file) else {
                continue
            }
            var count: Int = 0
            var broughtPlaces: Set<String> = []
            for page in graph.reachFollowingLinks(from: [start]).pages where broughtPaths.contains(page.fileURL.path) {
                count += 1
                broughtPlaces.insert(place(of: page.fileURL, in: course))
            }
            var broughtRows: [String] = []
            for row in rows where row.group != .aClass {
                if broughtPlaces.contains(row.place.precomposedStringWithCanonicalMapping) {
                    broughtRows.append(row.place)
                }
            }
            brings.counts[entry.place] = count
            brings.rows[entry.place] = broughtRows
        }
        return brings
    }

    /// The one merged plan for a press, and the counts it will report.
    ///
    /// `shownComingWith` is the rows the sheet showed coming with a ticked
    /// class (#398): the button counted them, so one that is not written after
    /// all — its class or its page changed while the sheet was open — is NAMED
    /// as changed since, like a row that went (plan review, S7). What it
    /// leaves behind follows its OWN tick like any other row's: a teacher's
    /// own untick of a brought row is remembered like any other untick, as
    /// Not Now remembers it (implementation review, note 6).
    static func plan(
        offer: LinksChecklistOffer,
        ticked: Set<String>,
        graph: AssistSectionGraph,
        classPages: [ClassPageSummary],
        forSection sectionNumber: Int,
        in course: Course,
        shownComingWith: Set<String>
    ) -> (plan: AssistPublishPlan, outcome: Outcome) {
        let pages: [String: AssistSectionPage] = pagesByPlace(graph, in: course)
        let naming: LinksChecklistNaming = LinksChecklistNaming(
            graph: graph, pagesByPlace: pages, rows: offer.rows,
            courseDirectoryURL: course.directoryURL, courseCode: course.code
        )
        var outcome: Outcome = Outcome()

        // What goes (#385): worked out from the rows AS THE SHEET SHOWED THEM,
        // less any page that has gone since — so a row under a gone page goes
        // only through another. A page made visible since stays in the
        // reckoning (it goes as it went), but nothing is FREED here: a row the
        // sheet showed locked is never written (plan-review finding 2).
        let goingAsShown: Set<String> = LinksChecklistGate.going(offer.rows, ticked: ticked)
        var promisedAsShown: Set<String> = goingAsShown
        for place in shownComingWith {
            promisedAsShown.insert(place)
        }
        var rowsStillThere: [LinksChecklistOffer.Row] = []
        for row in offer.rows where pages[row.place.precomposedStringWithCanonicalMapping] != nil {
            rowsStillThere.append(row)
        }
        let going: Set<String> = LinksChecklistGate.going(rowsStillThere, ticked: ticked)

        var rowPages: [AssistSectionPage] = []
        var untickedPages: [(place: String, path: String)] = []
        var followingPages: [(place: String, path: String)] = []
        var comingWithPages: [(place: String, path: String)] = []
        var rowMoves: [String: AssistPublishDateMove] = [:]
        var classFiles: [URL] = []
        for row in offer.rows {
            let key: String = row.place.precomposedStringWithCanonicalMapping
            guard let page = pages[key] else {
                if promisedAsShown.contains(row.place) {
                    outcome.changedSince.append(naming.name(ofPlace: row.place))
                }
                continue
            }
            if page.isVisibleToStudents && page.visibilityIsCertain {
                if promisedAsShown.contains(row.place) {
                    outcome.changedSince.append(naming.name(ofPlace: row.place))
                }
                continue
            }
            if shownComingWith.contains(row.place) {
                comingWithPages.append((place: row.place, path: page.fileURL.path))
            }
            if !ticked.contains(row.place) {
                // Counted only after the merge below: a ticked class may
                // bring this page with it.
                untickedPages.append((place: row.place, path: page.fileURL.path))
                continue
            }
            if !going.contains(row.place) {
                // Its own tick is on, but nothing it comes under goes.
                followingPages.append((place: row.place, path: page.fileURL.path))
                if goingAsShown.contains(row.place) && !shownComingWith.contains(row.place) {
                    outcome.changedSince.append(naming.name(ofPlace: row.place))
                }
                continue
            }
            if row.group == .aClass {
                classFiles.append(page.fileURL)
                continue
            }
            rowPages.append(page)
            switch row.why {
            case .dated:
                outcome.datedFromAClass += 1
            case .datedAsTheFirstClass:
                outcome.datedAsTheFirstClass += 1
            case .keepsItsDate:
                outcome.keptTheirDate += 1
            case .datedByTheBuild, .structuralNeverDated, .classNeverDated, .noClassToDateFrom:
                break
            }
            if let day = row.date, page.date != day {
                let takenFrom: String = LinksChecklistOffer.name(
                    ofPlace: row.claimedBy ?? offer.firstClassPlace ?? ""
                )
                rowMoves[page.fileURL.path] = AssistPublishDateMove(
                    page: page, from: page.date, to: day, takenFrom: takenFrom
                )
            }
        }

        // Each ticked class, the way publishing it by name would.
        var classChanges: [AssistPublishChange] = []
        var classMoves: [AssistPublishDateMove] = []
        var classNoRoom: [AssistSectionPage] = []
        var classFoundRight: [AssistSectionPage] = []
        // By FILE (#425's review, stack 1 item 1), as `classBrings` does.
        if !classFiles.isEmpty {
            let classPlan: AssistPublishPlan = AssistPublishPlanner.planPublishing(
                titles: [], files: classFiles, onOrAfter: nil, before: nil, graph: graph,
                classPages: classPages, forSection: sectionNumber, in: course
            )
            classChanges = classPlan.changes
            classMoves = classPlan.dateMoves
            classNoRoom = classPlan.noRoomForAKey
            classFoundRight = classPlan.pagesFoundRight
            for change in classPlan.changes {
                if change.becauseLinked {
                    outcome.broughtByClasses += 1
                } else {
                    outcome.classesPublished += 1
                }
            }
        }

        // The rows' own plan, then the classes' merged into it: one change
        // per page, and a class's date over a row's (ruling F2).
        let rowPlan: AssistPublishPlan = AssistPublishPlanner.planPublishing(
            exactly: rowPages, dateMoves: [], forSection: sectionNumber, in: course
        )
        var changes: [AssistPublishChange] = []
        var changedPaths: Set<String> = []
        for change in rowPlan.changes {
            changes.append(change)
            changedPaths.insert(change.page.fileURL.path)
        }
        for change in classChanges where !changedPaths.contains(change.page.fileURL.path) {
            changes.append(change)
            changedPaths.insert(change.page.fileURL.path)
        }
        var movesByPath: [String: AssistPublishDateMove] = rowMoves
        for move in classMoves {
            movesByPath[move.page.fileURL.path] = move
        }
        var moves: [AssistPublishDateMove] = []
        for path in movesByPath.keys.sorted() {
            if let move = movesByPath[path] {
                moves.append(move)
            }
        }
        var noRoom: [AssistSectionPage] = rowPlan.noRoomForAKey
        for page in classNoRoom {
            noRoom.append(page)
        }

        for change in changes {
            outcome.publishedPlaces.append(place(of: change.page.fileURL, in: course))
        }
        var declinedPaths: Set<String> = []
        for page in noRoom {
            declinedPaths.insert(page.fileURL.path)
        }
        for unticked in untickedPages {
            if changedPaths.contains(unticked.path) {
                outcome.cameWithAClass += 1
            } else {
                outcome.leftUntickedPlaces.append(unticked.place)
            }
        }
        outcome.leftUnticked = outcome.leftUntickedPlaces.count
        for following in followingPages {
            if changedPaths.contains(following.path) {
                outcome.cameWithAClass += 1
            } else {
                outcome.leftWithTheirPagePlaces.append(following.place)
            }
        }
        // Shown coming with a class, and not written after all: said, not
        // left to look like a choice (S7). A page the writer declined is
        // named by that sentence instead.
        for shown in comingWithPages where !changedPaths.contains(shown.path) && !declinedPaths.contains(shown.path) {
            outcome.changedSince.append(naming.name(ofPlace: shown.place))
        }
        outcome.leftWithTheirPage = outcome.leftWithTheirPagePlaces.count
        outcome.publishedPlaces.sort()
        for page in noRoom {
            outcome.declined.append(page.displayTitle)
        }

        var merged: AssistPublishPlan = AssistPublishPlan(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            publishes: true,
            unknownNames: [],
            namedPages: rowPages,
            changes: changes,
            alreadyRight: rowPlan.alreadyRight,
            noRoomForAKey: noRoom,
            kept: [],
            linkedClassesLeftAlone: [],
            dateMoves: moves
        )
        merged.pagesFoundRight = rowPlan.pagesFoundRight + classFoundRight
        return (plan: merged, outcome: outcome)
    }

    /// Press Publish: check, plan, write, and say so on the trail.
    /// `copyAlreadySaved` is Try Again's (#1068): the copy the stopped press
    /// saved, used while it is still there. `copyToReplace` is one saved
    /// before another change finished: the new copy is saved in its place.
    /// `whenTheCopyIsSaved` is called with the safety copy once it is saved, before
    /// the step waits for the Undo list (#899 mac-c): the sheet's wheel goes
    /// on turning, unspoken, while it waits.
    static func publish(
        offer: LinksChecklistOffer,
        ticked: Set<String>,
        course: Course,
        sectionNumber: Int,
        workspaceURL: URL,
        shownComingWith: Set<String>,
        copyAlreadySaved: URL? = nil,
        copyToReplace: URL? = nil,
        whenTheCopyIsSaved: @MainActor (URL) -> Void = { (_: URL) -> Void in }
    ) async -> Result {
        // A Rename folder holding the course is asked first (#1065).
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspaceURL.path, courseCode: course.code) {
            return .refused(CourseActivity.folderRenameIsUnderWay(course: course.displayCode))
        }
        if CourseActivity.courseIsBeingDeployedAtThePress(folderPath: workspaceURL.path, courseCode: course.code) {
            return .refused(LinksChecklistWording.deployUnderWay(course: course.displayCode))
        }
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL
        )
        let planned: (plan: AssistPublishPlan, outcome: Outcome) = plan(
            offer: offer, ticked: ticked, graph: graph,
            classPages: ClassPages.list(forSection: sectionNumber, in: course),
            forSection: sectionNumber, in: course, shownComingWith: shownComingWith
        )
        var outcome: Outcome = planned.outcome
        if planned.plan.changes.isEmpty && planned.plan.dateMoves.isEmpty && outcome.declined.isEmpty {
            rememberTheAnswer(offer: offer, leftUnticked: Set(outcome.leftUntickedPlaces),
                              course: course, sectionNumber: sectionNumber)
            if outcome.leftUnticked + outcome.leftWithTheirPage > 0 {
                noteSetAside(course: course, sectionNumber: sectionNumber, how: .someUnticked,
                             count: outcome.leftUnticked + outcome.leftWithTheirPage,
                             withTheirPage: outcome.leftWithTheirPage)
            }
            return .refused(LinksChecklistWording.nothingLeftToPublish)
        }
        // The safety copy first, as the Section menu's changes save one
        // (#912 pm-8): no page, record or Undo step is written until it is
        // saved, and none at all when it cannot be.
        let safetyCopy: URL
        if let copyAlreadySaved, FileManager.default.fileExists(atPath: copyAlreadySaved.path) {
            safetyCopy = copyAlreadySaved
        } else {
            do {
                safetyCopy = try await CourseArchiver.$copyToReplace.withValue(copyToReplace) {
                    return try await saveTheSafetyCopy(
                        of: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL
                    )
                }
            } catch {
                return .backupStopped(BackupStopped(course: course.displayCode, notDone: .nothingChanged, error: error))
            }
        }
        whenTheCopyIsSaved(safetyCopy)
        // ONE step through the door (#899, U3): the pages, the answer, and
        // the later classes it published kept, all or none. The front page
        // is not repointed for the checklist (#379, ruling F1).
        let step: JournaledStep = JournaledStep(
            course: course, section: sectionNumber, maker: UndoStepMaker.sheet(LinksChecklistAnswered.publishActionKey)
        )
        do {
            let applied: AssistPublishPlanner.PlannedWrites = try AssistPublishPlanner.planWrites(
                planned.plan, forSection: sectionNumber, in: course, into: step
            )
            for title in applied.leftAlone where !outcome.declined.contains(title) {
                outcome.declined.append(title)
            }
            rememberTheAnswer(offer: offer, leftUnticked: Set(outcome.leftUntickedPlaces),
                              course: course, sectionNumber: sectionNumber, into: step)
            keepTheLaterClassesItPublished(
                outcome.publishedPlaces, course: course, sectionNumber: sectionNumber,
                today: CalendarDay.today(), into: step
            )
        } catch {
            // A page the plan needs could not be read: nothing was written.
            return .refused(AssistToolRefusal.unreadablePage(offer.course).message)
        }
        // Made off the main actor (#899 mac-c, as u7-11b's sheets): while
        // another change holds the Undo list the window keeps answering, the
        // sheet open with Publish and Not Now greyed.
        do {
            try await step.makeTryingAgain()
        } catch {
            return refusal(
                for: error, of: step, graph: graph, offer: offer, in: course, publishing: outcome
            )
        }
        SectionProblems.shared.noteThePagesChanged()
        for line in linesOnceMade(outcome, course: course, sectionNumber: sectionNumber) {
            line.write()
        }
        return .published(outcome)
    }

    /// What the trail says once the pages are published: at once, or, when
    /// only some of them were, when Finish has worked
    /// (`ChangeLeftPartWay.linesOnceFinished`).
    static func linesOnceMade(
        _ outcome: Outcome, course: Course, sectionNumber: Int
    ) -> [ChangeLeftPartWay.TrailLine] {
        var lines: [ChangeLeftPartWay.TrailLine] = [ChangeLeftPartWay.TrailLine(
            event: .pagesPublishedFromLinksChecklist,
            says: publishedLine(outcome, noun: course.configuration.classNoun),
            course: course.code, section: sectionNumber
        )]
        let leftHidden: Int = outcome.leftUnticked + outcome.leftWithTheirPage
        if leftHidden > 0 {
            lines.append(ChangeLeftPartWay.TrailLine(
                event: .linksChecklistSetAside,
                says: setAsideLine(how: .someUnticked, count: leftHidden, withTheirPage: outcome.leftWithTheirPage),
                course: course.code, section: sectionNumber
            ))
        }
        if !outcome.declined.isEmpty {
            lines.append(ChangeLeftPartWay.TrailLine(
                event: .pageSettingsLeftAsTheyWere,
                says: ActivityTrail.pageSettingsLeftAsTheyWereLine(
                    act: "publishing pages that links lead to", pages: outcome.declined.count
                ),
                course: course.code, section: sectionNumber
            ))
        }
        return lines
    }

    /// What the sheet says when the door refused the press (the first
    /// review of U3a, LOW 7). Every refusal wrote nothing (the press is one
    /// step, all or none), and each is said with the words already used for
    /// it: a page changed since it was checked is
    /// `linksChecklist.wording.pageChangedSince`, named as the sheet names a
    /// page; a file that really cannot be read just now is the
    /// unreadable-page sentence, as before; a file that could not be put
    /// back is Publish Pages' own table and buttons (ruling 225.G2); anything else (a full disk, a file in use, a
    /// list that could not take the step) names the page that could not be
    /// saved, with Try Again (#1068, `SaveThatStopped`). `outcome` is
    /// what the press was publishing.
    static func refusal(
        for error: Error, of step: JournaledStep, graph: AssistSectionGraph,
        offer: LinksChecklistOffer, in course: Course, publishing outcome: Outcome = Outcome()
    ) -> Result {
        let change: SaveThatStopped.Change = .published(theTickedPages)
        if var left = ChangeLeftPartWay.from(error, change: change, course: course, section: offer.section) {
            left.linesOnceFinished = linesOnceMade(outcome, course: course, sectionNumber: offer.section)
            return .leftPartWay(left)
        }
        if ChangeLeftPartWay.isSomeOfItMade(error) {
            // The step cannot be found again to be put right: the title alone.
            var pages: [String] = []
            for place in outcome.publishedPlaces {
                pages.append(LinksChecklistOffer.name(ofPlace: place))
            }
            return .refused(ChangeLeftPartWay.title(
                of: change, noun: course.configuration.classNoun, pagesChanged: pages
            ))
        }
        guard case JournaledStepError.refused(let refusal, _) = error else {
            return theSaveStopped(error, in: course)
        }
        switch refusal {
        case .changedSince(let firstPath, _):
            if let name = pageName(atStepPath: firstPath, of: step, graph: graph, offer: offer, in: course) {
                return .refused(LinksChecklistWording.pageChangedSince(name: name))
            }
        case .cannotTellNow(let path):
            // "Could not be read" only for a file that really cannot be read
            // now; a page that is a link, or a folder, cannot be checked and
            // so is not written, which the could-not-be-saved sentence says
            // (the second review of U3a, LOW 3).
            if UndoItem.read(at: stepURL(atStepPath: path, of: step)) == .unreadable {
                return .refused(AssistToolRefusal.unreadablePage(offer.course).message)
            }
        case .fileIsInUse, .couldNotWrite, .contentMissing, .notReadable, .websiteBeforeUnknown:
            break
        }
        return theSaveStopped(error, in: course)
    }

    /// The press's own title over the page that could not be saved, or why: always
    /// "The pages you ticked" (page four, row 5).
    private static func theSaveStopped(_ error: Error, in course: Course) -> Result {
        guard let stopped = SaveThatStopped.from(
            error, change: .published(theTickedPages), course: course.displayCode, workingFolder: course.workingFolderURL
        ) else {
            return .refused(nothingWasChanged(error.localizedDescription))
        }
        return .saveStopped(stopped)
    }

    /// "Nothing was changed: " before what went wrong: the one place the
    /// checklist's refusals put it (#912 pm-8).
    static func nothingWasChanged(_ problem: String) -> String {
        return "Nothing was changed: " + problem
    }

    /// Saves the safety copy Publish makes before it changes any page: the
    /// Section menu's copy, named and listed in Backups as any Section menu
    /// change's is, with the Section menu's trail line (#912 pm-8).
    static func saveTheSafetyCopy(of course: Course, sectionNumber: Int, workspaceURL: URL) async throws -> URL {
        let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses")
        let started: Date = Date()
        do {
            let backupURL: URL = try await copyMaker(
                course, coursesDirectoryURL, .menu(sectionNumber: sectionNumber, inMenu: .section)
            )
            ActivityTrail.noteASectionMenuCopy(
                course: course, section: sectionNumber, inMenu: .section, started: started, saved: .success(backupURL)
            )
            return backupURL
        } catch {
            ActivityTrail.noteASectionMenuCopy(
                course: course, section: sectionNumber, inMenu: .section, started: started, saved: .failure(error)
            )
            throw error
        }
    }

    /// The page at a path the door named (inside the working folder, or the
    /// whole path for a step that cannot be named), as the sheet names it;
    /// nil when it is not one of the section's pages (the answered record,
    /// the kept record).
    static func pageName(
        atStepPath path: String, of step: JournaledStep, graph: AssistSectionGraph,
        offer: LinksChecklistOffer, in course: Course
    ) -> String? {
        let fileURL: URL = stepURL(atStepPath: path, of: step)
        let wanted: String = UndoFolderPlaces.canonicalPath(of: fileURL)
        let pages: [String: AssistSectionPage] = pagesByPlace(graph, in: course)
        for (place, page) in pages where UndoFolderPlaces.canonicalPath(of: page.fileURL) == wanted {
            let naming: LinksChecklistNaming = LinksChecklistNaming(
                graph: graph, pagesByPlace: pages, rows: offer.rows,
                courseDirectoryURL: course.directoryURL, courseCode: course.code
            )
            return naming.name(ofPlace: place)
        }
        return nil
    }

    /// The file at a path the door named: inside the working folder, or the
    /// whole path for a step that cannot be named.
    static func stepURL(atStepPath path: String, of step: JournaledStep) -> URL {
        if !path.hasPrefix("/"), let root = step.workingFolderURL {
            return root.appendingPathComponent(path)
        }
        return URL(fileURLWithPath: path)
    }

    /// A class the teacher published from this checklist is a class they
    /// CHOSE to put up, so one dated after the next class day is recorded as
    /// kept at its date (#475, `file-formats.json` → `laterClassesKept`) —
    /// otherwise the next Deploy would offer to hide it again, its link would
    /// go dead, and the next build's checklist would offer it back: the two
    /// questions undoing each other (#457 batch B's review, finding 2).
    static func keepTheLaterClassesItPublished(
        _ places: [String], course: Course, sectionNumber: Int, today: CalendarDay,
        into step: JournaledStep? = nil
    ) {
        var published: Set<String> = []
        for place in places {
            published.insert(place)
        }
        // Read as the step will leave the pages: the classes this press
        // publishes are not on the disk yet when it is one step (#899, U3).
        var flagged: [ClassesDatedLater.Flagged] = []
        if let step {
            flagged = step.whilePlanning {
                return ClassesDatedLater.flagged(forSection: sectionNumber, in: course, today: today)
            }
        } else {
            flagged = ClassesDatedLater.flagged(forSection: sectionNumber, in: course, today: today)
        }
        var kept: [ClassesDatedLater.Flagged] = []
        for page in flagged where published.contains(page.place) {
            kept.append(page)
        }
        ClassesDatedLater.keep(kept, forSection: sectionNumber, in: course, into: step)
    }

    /// Press Dismiss on the band's line (#991): the whole offer is answered,
    /// each page's tick as it would have started.
    static func dismiss(offer: LinksChecklistOffer, answered: LinksChecklistAnswered?, course: Course, sectionNumber: Int) {
        var unticked: Set<String> = []
        for row in offer.rows where !LinksChecklistGate.startsTicked(row, answered: answered) {
            unticked.insert(row.place)
        }
        rememberTheAnswer(
            offer: offer, leftUnticked: unticked, course: course, sectionNumber: sectionNumber,
            actionKey: LinksChecklistAnswered.dismissActionKey
        )
        noteSetAside(course: course, sectionNumber: sectionNumber, how: .dismissed, count: offer.rows.count,
                     withTheirPage: 0)
    }

    /// Press Not Now in the list: nothing is answered, so the band's line
    /// stays (#991); only the trail says it was pressed.
    static func noteNotNow(count: Int, course: Course, sectionNumber: Int) {
        noteSetAside(course: course, sectionNumber: sectionNumber, how: .notNow, count: count, withTheirPage: 0)
    }

    /// How pages came to be left hidden, as the trail says it.
    enum SetAside: String {
        case dismissed = "Dismiss"
        case notNow = "Not Now"
        case someUnticked = "some unticked"
    }

    /// Records the answer. `leftUnticked` is what the teacher left unticked:
    /// for Dismiss every row that starts unticked, for Publish only those no
    /// ticked class brought — never a row left only because the row it comes
    /// under was left (#385).
    static func rememberTheAnswer(offer: LinksChecklistOffer, leftUnticked unticked: Set<String>,
                                  course: Course, sectionNumber: Int, into step: JournaledStep? = nil,
                                  actionKey: String = LinksChecklistAnswered.publishActionKey) {
        let answered: LinksChecklistAnswered = LinksChecklistAnswered(offered: offer.places, leftUnticked: unticked)
        try? answered.write(
            courseDirectory: course.directoryURL, section: sectionNumber, into: step, actionKey: actionKey
        )
    }

    static func noteSetAside(course: Course, sectionNumber: Int, how: SetAside, count: Int, withTheirPage: Int) {
        ActivityTrail.note(
            .linksChecklistSetAside,
            setAsideLine(how: how, count: count, withTheirPage: withTheirPage),
            course: course.code, section: sectionNumber
        )
    }

    /// `count` is EVERY page left hidden, of both kinds; `withTheirPage` how
    /// many of those were left only because the page they come under was
    /// (#385; 0 for Dismiss and Not Now, where the press itself leaves every row).
    static func setAsideLine(how: SetAside, count: Int, withTheirPage: Int) -> String {
        let pages: String = count == 1 ? "1 page" : "\(count) pages"
        return "left pages hidden that links lead to — \(how.rawValue), \(pages) left hidden "
             + "(\(withTheirPage) with the page they come under)"
    }

    /// The trail line for a press that published: counts, then the places,
    /// at most ten — names, never anything written on a page.
    static func publishedLine(_ outcome: Outcome, noun: ClassNoun) -> String {
        let count: Int = outcome.publishedPlaces.count
        let pages: String = count == 1 ? "1 page" : "\(count) pages"
        let classes: String = "\(outcome.classesPublished) \(noun.counted(outcome.classesPublished))"
        var shown: [String] = []
        for place in outcome.publishedPlaces where shown.count < 10 {
            shown.append(place)
        }
        var names: String = shown.joined(separator: ", ")
        if count > shown.count {
            names += " and \(count - shown.count) more"
        }
        return "published pages that links led to — \(pages) (\(outcome.datedFromAClass) dated from a \(noun.singular), "
             + "\(outcome.datedAsTheFirstClass) dated as the first \(noun.singular), \(outcome.keptTheirDate) kept their date), "
             + "\(classes) bringing \(outcome.broughtByClasses) more (\(outcome.cameWithAClass) of them on the list), "
             + "\(outcome.leftUnticked) left unticked, "
             + "\(outcome.leftWithTheirPage) left with the page they come under: \(names)"
    }

    /// The trail line for putting the checklist in front of the teacher, from
    /// the sheet as it opens: `ticked` counts the rows SHOWN ticked — what
    /// Publish would write as offered — not the rows whose own tick is on
    /// (#385): the rows that go and, since #398, the rows a ticked class
    /// brings (none when the sheet opens, since no class starts ticked).
    static func offeredLine(model: LinksChecklistSheetModel) -> String {
        var listedUnder: Int = 0
        for shown in LinksChecklistGate.shownOrder(model.rows) where shown.depth > 0 {
            listedUnder += 1
        }
        return offeredLine(model.rows, going: model.shownTicked.count, listedUnder: listedUnder, occasion: model.occasion, noun: model.noun)
    }

    static func offeredLine(
        _ rows: [LinksChecklistOffer.Row], going: Int, listedUnder: Int, occasion: LinksChecklistGate.Occasion, noun: ClassNoun
    ) -> String {
        var fromAClass: Int = 0
        var other: Int = 0
        var classes: Int = 0
        for row in rows {
            switch row.group {
            case .fromAClass:
                fromAClass += 1
            case .notReachedByAClass:
                other += 1
            case .aClass:
                classes += 1
            }
        }
        return "offered to publish pages that links lead to \(occasion.rawValue) — \(fromAClass) used by a \(noun.singular), "
             + "\(other) linked from other pages, \(classes) \(noun.plural); \(listedUnder) listed under another page; "
             + "\(going) ticked"
    }
}

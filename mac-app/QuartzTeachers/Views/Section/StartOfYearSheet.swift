import AppKit
import SwiftUI
import Observation

/// A request to open the sheet, from the section's context menu. Edit >
/// Undo takes Get Ready back (Round 33 number 3); the sheet has no undo of
/// its own.
struct StartOfYearRequest: Identifiable {

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int

    // MARK: - Computed properties

    var id: String {
        return "\(course.code)-section\(sectionNumber)-ready"
    }
}

/// Everything the sheet shows and does, apart from the drawing — so it can be
/// tested without a window (`StartOfYearSheetModelTests`).
@Observable
@MainActor
final class StartOfYearSheetModel {

    // MARK: - Types

    enum Stage {
        case reading
        case ready(StartOfYearPlan)
        case working
        case done(StartOfYearPreparation.Done)
        case problem(String)
        /// A page could not be saved and every page was put back (#1068),
        /// with the plan Try Again carries out, which stays drawn behind the
        /// alert that says so.
        case saveStopped(SaveThatStopped, StartOfYearPlan)

        /// The backup saved first could not be saved (ruling 222.2), the plan
        /// behind the alert in the same way.
        case backupStopped(BackupStopped, StartOfYearPlan)

        /// Only some of the pages were hidden and they could not be put back
        /// (#1068, drawing 26b), the plan behind the alert in the same way.
        case leftPartWay(ChangeLeftPartWay, StartOfYearPlan)

        /// Put Everything Back or Finish has worked, and another program's
        /// versions of several pages were kept (`VersionsKeptStep`).
        case versionsKept(AnotherProgramChangedAPage)

        /// The working folder is away (#1068, ruling 225.5): the plan Try
        /// Again carries out, or nil when none could be read yet.
        case folderAway(StartOfYearPlan?)

        /// Put Everything Back or Finish has worked: the sheet closes.
        case settled
    }

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int
    let workspaceURL: URL

    /// Said above the list when Go found the section had changed.
    var notice: String?

    private(set) var stage: Stage = .reading

    /// The last stop, for the alert over the sheet; nil once tried again.
    private(set) var stoppedChange: StoppedChange?

    /// The sheet is no longer on its window: nobody reads what it says.
    private var sheetHasGone: Bool = false

    /// The window's commands, which remember a front page left behind.
    /// Asked when Go or Try Again has ended, never while the sheet is drawn:
    /// the first asking makes them.
    private let windowsVerbs: () -> SectionVerbs?

    /// The day "already taught" is counted from. Injectable for tests.
    private let readToday: () -> CalendarDay

    /// How the backup is made. Injectable so a test can make it fail; it
    /// receives why the copy is made, which `StartOfYearPreparation`
    /// passes as `.beforeAnAction` (785b-4).
    private let backUp: (Course, URL, BackupOccasion) async throws -> URL

    /// The copy the stopped Go saved, which Try Again uses (#1068).
    private var copyOfTheStoppedGo: URL?

    /// A copy saved before another change finished, which the next Go saves a
    /// new one in place of (`theCopyOfTheCourse`).
    private var copyToReplace: URL?

    /// When this section's own scheduled deploy will run, if one is set.
    /// Injectable so a test can show the sheet with that warning (#589's
    /// worst case) without setting a real one.
    private let readScheduledDeploy: (Course, Int, URL) -> Date?

    // MARK: - Computed properties

    /// The plan the sheet draws: the one waiting for Go, or the one behind
    /// the alert when Go was stopped.
    var planShown: StartOfYearPlan? {
        switch stage {
        case .ready(let plan), .saveStopped(_, let plan), .backupStopped(_, let plan), .leftPartWay(_, let plan):
            return plan
        case .folderAway(let plan):
            return plan
        default:
            return nil
        }
    }

    /// The versions the sheet is telling of, or nil at any other step.
    var versionsKept: AnotherProgramChangedAPage? {
        if case .versionsKept(let kept) = stage {
            return kept
        }
        return nil
    }

    var title: String {
        if let versionsKept {
            return versionsKept.title
        }
        return StartOfYearWording.sheetTitle(course: course.displayCode, section: String(sectionNumber))
    }

    // MARK: - Initializer

    init(course: Course,
         sectionNumber: Int,
         workspaceURL: URL,
         windowsVerbs: @escaping () -> SectionVerbs? = { return nil },
         today: @escaping () -> CalendarDay = { return CalendarDay.today() },
         backUp: @escaping (Course, URL, BackupOccasion) async throws -> URL = { course, coursesDirectoryURL, occasion in
             return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
         },
         scheduledDeploy: @escaping (Course, Int, URL) -> Date? = { course, sectionNumber, workspaceURL in
             return ScheduledDeploy.nextRun(
                 courseCode: course.code, sectionNumber: sectionNumber, inWorkingFolder: workspaceURL
             )
         }) {
        self.course = course
        self.sectionNumber = sectionNumber
        self.workspaceURL = workspaceURL
        self.windowsVerbs = windowsVerbs
        self.readToday = today
        self.backUp = backUp
        self.readScheduledDeploy = scheduledDeploy
    }

    // MARK: - Functions

    /// Read the section and show what would happen.
    func load() {
        let scheduled: Date? = readScheduledDeploy(course, sectionNumber, workspaceURL)
        switch StartOfYearPlanner.plan(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL,
            today: readToday(), scheduledDeploy: scheduled
        ) {
        case .failure(let problem):
            if let away = FolderThatIsAway.look(atPath: workspaceURL.path) {
                // A section with no pages, read from a folder that has gone.
                say(away, over: nil)
                return
            }
            stage = .problem(problem.sentence)
        case .success(let plan):
            stage = .ready(plan)
        }
    }

    /// Press Go.
    func goAhead() async {
        guard case .ready(let plan) = stage else {
            return
        }
        copyOfTheStoppedGo = nil
        await carryOut(plan)
    }

    /// Press Try Again: the same plan from the start, held to the pages as
    /// they are now, so one that has changed is shown before it is carried out.
    /// Where only the front page is behind, it alone is tried (#1175).
    func tryAgain() async {
        switch stage {
        case .done(let done):
            guard let behind = stoppedChange?.frontPage else {
                return
            }
            stoppedChange = nil
            stage = .working
            let stillBehind: FrontPageStillShows? = await StartOfYearPreparation.tryTheFrontPageAgain(behind, in: course)
            stage = .done(done)
            say(stillBehind)
        case .saveStopped(_, let plan), .backupStopped(_, let plan):
            await carryOut(plan)
        case .folderAway(let plan):
            if let plan {
                await carryOut(plan)
                return
            }
            stoppedChange = nil
            load()
        default:
            return
        }
    }

    /// The working folder is away (#1068, ruling 225.5), over the plan if one
    /// was read.
    private func say(_ away: FolderThatIsAway, over plan: StartOfYearPlan?) {
        stage = .folderAway(plan)
        stoppedChange = StoppedChange.theFolderIsAway(away)
    }

    private func carryOut(_ plan: StartOfYearPlan) async {
        stoppedChange = nil
        stage = .working
        let outcome: StartOfYearPreparation.Outcome = await StartOfYearPreparation.carryOut(
            shownFingerprint: plan.fingerprint,
            forSection: sectionNumber,
            in: course,
            workspaceURL: workspaceURL,
            today: readToday(),
            copyAlreadySaved: copyOfTheStoppedGo,
            copyToReplace: copyToReplace,
            backUp: backUp
        )
        switch outcome {
        case .done(let done):
            stage = .done(done)
            say(done.frontPageStillShows)
        case .changedSinceShown(let fresh):
            notice = StartOfYearWording.changedSinceShown
            stage = .ready(fresh)
        case .refused(let sentence):
            if let away = FolderThatIsAway.look(atPath: workspaceURL.path) {
                say(away, over: plan)
                return
            }
            stage = .problem(sentence)
        case .saveStopped(let stopped, let copy):
            // One saved before another change finished does not hold it, so
            // Try Again saves a new one in its place.
            copyOfTheStoppedGo = stopped.isForAnotherChange ? nil : copy
            copyToReplace = stopped.isForAnotherChange ? copy : nil
            stage = .saveStopped(stopped, plan)
            stoppedChange = StoppedChange(stopped)
        case .backupStopped(let stopped):
            copyOfTheStoppedGo = nil
            stage = .backupStopped(stopped, plan)
            stoppedChange = StoppedChange(stopped)
        case .leftPartWay(let left, let copy):
            copyOfTheStoppedGo = copy
            say(left, over: plan)
        }
    }

    /// Put Everything Back or Finish, in the alert: the wheel while it works,
    /// then the sheet closes, or the same is said again as it stands now.
    func settle(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async {
        guard case .leftPartWay(_, let plan) = stage else {
            return
        }
        stoppedChange = nil
        stage = .working
        let stillLeft: ChangeLeftPartWay?
        if wish == .everythingMade {
            stillLeft = await ChangesLeftPartWay.shared.finish(left)
        } else {
            stillLeft = await ChangesLeftPartWay.shared.putEverythingBack(left)
        }
        if let stillLeft {
            say(stillLeft, over: plan)
        } else {
            stage = .settled
        }
    }

    private func say(_ left: ChangeLeftPartWay, over plan: StartOfYearPlan) {
        if let kept = left.anotherProgramsVersion, kept.isSaidInATable {
            stage = .versionsKept(kept)
            return
        }
        stage = left.wasPutBackElsewhere ? .saveStopped(left.notMade, plan) : .leftPartWay(left, plan)
        stoppedChange = StoppedChange(left)
    }

    /// Get Ready is done, and the front page is behind: the alert is over
    /// the answer (#1175). The window remembers it, or forgets it once right.
    private func say(_ behind: FrontPageStillShows?) {
        windowsVerbs()?.rememberTheFrontPage(leftBehind: behind, forSection: sectionNumber, in: course)
        if let behind {
            if !sheetHasGone {
                behind.noteThatItIsSaid()
            }
            stoppedChange = StoppedChange(behind)
        } else {
            FrontPageLeftBehind.forgetUnlessStillBehind(forSection: sectionNumber, in: course)
        }
    }

    /// The alert's Done, where the sheet stays with its answer to read. A
    /// front page left behind is remembered for the next preview or deploy
    /// (ruling 227.5).
    func letGoOfTheStop() {
        if let behind = stoppedChange?.frontPage {
            FrontPageLeftBehind.leave(behind, in: course, windowsVerbs: windowsVerbs())
        }
        stoppedChange = nil
    }

    /// The sheet has gone with its message up: a front page left behind is
    /// remembered as at Done.
    func theSheetWentAway() {
        sheetHasGone = true
        if stoppedChange?.frontPage != nil {
            letGoOfTheStop()
        }
    }
}

/// The sheet: what getting a section ready would do, every page with its
/// reason, and the result (#96).
///
/// The plan is a table since #589 — a row for every page going into draft,
/// with its folder and why, the look #524 gave Publish Pages — between two
/// capped areas: what must be read before Go above it, and what stays and
/// what follows below it. Its height budget is in `tallestPlanTable`.
struct StartOfYearSheet: View {

    // MARK: - Stored properties

    @State var model: StartOfYearSheetModel

    /// The table's order: plan order (classes, then pages) to begin with; a
    /// column header sorts by that column (#589, as #524).
    @State var planSortOrder: [KeyPathComparator<StartOfYearPlanRow>] = [KeyPathComparator(\.position)]

    @Environment(\.dismiss) var dismiss

    /// The one budget for the plan (#589): the whole sheet, in its worst case
    /// — the "changed since" notice, all three warnings, a page with no room
    /// for a key, links left pointing at hidden pages and more rows than fit —
    /// must stay within `CopyPageChecklist.tallestSheet` (620 pt, a 13-inch Air
    /// at "Larger Text"), or Cancel and Go go off the bottom of the screen.
    /// Measured with the real sheet (`StartOfYearPlanTableTests`): about 52
    /// for the title band, 20 for the bottom margin, 12 between each part,
    /// about 22 for the buttons and 36 for the two summary lines, which leaves
    /// about 440 for the three parts that grow. #524's twelve rows (318 pt)
    /// did not fit: they left about 120 for everything above and below.
    ///
    /// Five rows on one line each; fewer when a reason takes two lines. The
    /// sixth went to the notes, so the no-room note is whole in the worst
    /// case (#589's fixes review, R1: it ended at 120 pt).
    static let mostPlanRowsShown: Int = 5

    /// The notice, the warnings and the intro, above the table. The warnings
    /// come FIRST, because they are what must be read before Go, and the cap
    /// is set so that in the worst case — the notice and all three warnings,
    /// the scheduled deploy's on two lines — every warning is in view without
    /// scrolling, and the first line of the intro too when the first class's
    /// title is short (all 9,800 example class titles are 14 characters or
    /// fewer); the warnings alone stay in view up to a title of about 95
    /// characters, since `firstClassIsHidden` quotes it (#589's fixes review,
    /// F2). At 100 pt the third warning, the one about a scheduled deploy,
    /// was below the fold, and on a first showing with three warnings none of
    /// the intro was (#589's implementation review, S1). Pinned by
    /// `StartOfYearPlanTableTests.testEveryWarningAndTheIntrosFirstLineAreInView`
    /// and `testTheWarningsStayInViewWithALongFirstClassTitle`.
    static let tallestPlanIntro: CGFloat = 156

    /// The gap between the notice, the warnings and the intro: 6 rather than
    /// 8, which is what lets the cap above hold them all.
    static let planIntroSpacing: CGFloat = 6

    /// Everything under the table, at least, in the order it must be read
    /// before Go (`planNotes`): publishing from now on, the links left, the
    /// pages with no room for a key, then already in draft and what stays. The area
    /// also takes whatever height a short table leaves unused
    /// (`notesCap(for:)`), so a plan of a few rows shows its notes whole. In
    /// the worst case the first three end inside this floor (at 48, 80 and
    /// 120 pt), and the commonest sheet (a full table, nothing extra) shows
    /// publishing and what stays whole (104 pt). At 76 pt with the must-read
    /// sentences LAST, publishing was clipped on every sheet (#589's fixes
    /// reviews, F1, R1, R2). Pinned by `testTheSentencesUnderTheTableAreInView`.
    static let tallestPlanNotes: CGFloat = 120

    /// A row whose reason takes two lines (#589's plan review: the longest
    /// reason, "only “…” links to it, and students will not see that page",
    /// is about 400 pt and was cut at its useful half on one line). MEASURED
    /// on the real bordered table, macOS 26: 24 pt on one line, 40 on two.
    static let twoLineRowHeight: CGFloat = 40

    /// The widest reason that still fits on one line in the Why column, in
    /// the system font. MEASURED: in the 560-point sheet the column is 254 pt
    /// wide (248.5 when the table shows a scroll bar), and text up to about
    /// 250 pt stays on one line. Set a little under the narrower case, so a
    /// misjudged row leaves a band of a few points rather than a scroll.
    static let widestOneLineReason: CGFloat = 244

    /// The sheet's width to open with, and the narrowest it can be made
    /// (#621). The two-line arithmetic above is worked out at this width:
    /// Page, Folder and Why are 124/94/254 here (118.5/88.5/248 with a
    /// scroll bar), as they were before the sheet could be resized.
    static let width: CGFloat = 560

    /// The stages other than the plan: at least this tall, and at most
    /// `tallestOtherStage` to open with, then they scroll.
    static let shortestOtherStage: CGFloat = 200
    static let tallestOtherStage: CGFloat = 460

    // MARK: - Computed properties

    static var tallestPlanTable: CGFloat {
        return ListTableMetrics.height(forRowCount: mostPlanRowsShown, showsHeader: true)
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            // Every stage stays flexible (#621), as in `SectionVerbSheet`:
            // one stack before the flexible frame, which takes any height
            // the teacher adds at the top, so the buttons stay at the bottom.
            VStack(alignment: .leading, spacing: 12) {
                if let plan = model.planShown {
                    // No outer scroll view for the plan (#589): the table
                    // scrolls inside itself, and a scroll inside a scroll is
                    // the shape every list here has refused.
                    planView(plan)
                } else if let kept = model.versionsKept {
                    VersionsKeptStep(kept: kept)
                } else {
                    // As tall as what it says, from 200 to 460 pt, to open
                    // with — the size these stages always had — and every
                    // point added after that (#621). A `maxHeight: 460` here
                    // made the sheet's largest size 460 pt of content, so a
                    // sheet made taller at the plan was held to it.
                    CappedScrollArea(cap: StartOfYearSheet.tallestOtherStage, growsWithItsSheet: true) {
                        VStack(alignment: .leading, spacing: 10) {
                            content
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .frame(minHeight: StartOfYearSheet.shortestOtherStage)
                }
            }
            .frame(maxHeight: .infinity, alignment: .top)
            buttons
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(model.title)
        // 560 wide and its content's height to open with, which is also the
        // smallest it can be made; no largest (#621).
        .frame(minWidth: StartOfYearSheet.width, idealWidth: StartOfYearSheet.width, maxWidth: .infinity)
        .background(SheetGrowsToItsMinimum(fitsItsContent: model.versionsKept != nil).accessibilityHidden(true))
        .onAppear {
            model.load()
        }
        // The window it hangs from is known once the message is up.
        .modifier(ToldWhenItsSheetGoes(
            stage: model.stoppedChange != nil, theSheetWentAway: model.theSheetWentAway
        ))
        .stoppedChangeAlert(model.stoppedChange, leave: {
            if model.stoppedChange?.closesItsSheet == false {
                model.letGoOfTheStop()
                return
            }
            dismiss()
        }, tryAgain: {
            Task { @MainActor in
                await model.tryAgain()
            }
        }, settle: { (left: ChangeLeftPartWay, wish: UndoSettleWish) in
            Task { @MainActor in
                await model.settle(left, wish)
                if case .settled = model.stage {
                    dismiss()
                }
            }
        })
        // `.contain` BEFORE the identifier, or not at all (#366, the rule of
        // #353): SwiftUI applies an identifier on a stack to every element
        // inside it, and the inner identifiers (startOfYearGo)
        // never reach the tree — Cancel and Go both read
        // back as "startOfYearSheet". After the identifier it does nothing;
        // `ContainerIdentifierTripwireTests` checks the order.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("startOfYearSheet")
        // Resizable, and opened at the size above (#621, as Publish Pages).
        .presentationSizing(.fitted)
    }

    // MARK: - Parts

    @ViewBuilder
    var content: some View {
        switch model.stage {
        case .reading, .working, .settled, .folderAway(nil):
            ProgressView()
                .accessibilityLabel(Text(StartOfYearWording.wheel))
                .frame(maxWidth: .infinity)
        case .problem(let sentence):
            Text(sentence)
        case .ready, .saveStopped, .backupStopped, .leftPartWay, .versionsKept, .folderAway:
            // Drawn by `body`, outside the scroll view (#589).
            EmptyView()
        case .done(let done):
            Text(StartOfYearWording.done(pages: StartOfYearWording.pages(done.pagesWritten)))
            if !done.leftAlone.isEmpty {
                StatusColour.warning.sentence(AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: done.leftAlone))
            }
            if let note = done.previewNote {
                Text(note)
                    .foregroundStyle(.secondary)
            }
            Text(StartOfYearWording.takeThisBack(backup: done.backupFileName))
                .foregroundStyle(.secondary)
        }
    }

    /// The plan (#589): what must be read before Go; a summary over a
    /// read-only table with a row for every page going into draft; and the
    /// rest of what the plan says, under it. Every sentence is the one it
    /// was before the table; only the two lists of lines became rows.
    @ViewBuilder
    func planView(_ plan: StartOfYearPlan) -> some View {
        let first: String = plan.firstClass.displayTitle
        let rows: [StartOfYearPlanRow] = plan.tableRows()
        CappedScrollArea(cap: StartOfYearSheet.tallestPlanIntro) {
            VStack(alignment: .leading, spacing: StartOfYearSheet.planIntroSpacing) {
                StartOfYearSheet.mustBeReadBeforeGo(plan, notice: model.notice)
                Text(StartOfYearWording.intro(first: first, noun: plan.noun.singular))
                    .fixedSize(horizontal: false, vertical: true)
                if plan.changesNothing {
                    Text(StartOfYearWording.nothingToDo(first: first, nouns: plan.noun.plural))
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("startOfYearPlanIntro")
        }
        if !rows.isEmpty {
            planSummary(plan)
            planTable(rows)
        }
        CappedScrollArea(cap: StartOfYearSheet.notesCap(for: rows)) {
            StartOfYearSheet.planNotes(plan, first: first)
                .accessibilityElement(children: .contain)
                .accessibilityIdentifier("startOfYearPlanNotes")
        }
    }

    /// The notice and the warnings, first in the area above the table. Its
    /// own function so a test can lay out exactly these and check they fit
    /// under the area's cap.
    @ViewBuilder
    static func mustBeReadBeforeGo(_ plan: StartOfYearPlan, notice: String?) -> some View {
        if let notice {
            StatusColour.warning.sentence(notice)
                .fixedSize(horizontal: false, vertical: true)
        }
        ForEach(plan.warnings(), id: \.self) { (warning: String) in
            Label(warning, systemImage: "exclamationmark.triangle")
                .foregroundStyle(StatusColour.warning.style)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    /// The two headings the lists had, as the lines over the table: how many
    /// classes, and how many other pages.
    func planSummary(_ plan: StartOfYearPlan) -> some View {
        let classChanges: Int = plan.draftsThatChange(plan.classDrafts).count
        let pageChanges: Int = plan.draftsThatChange(plan.pageDrafts).count
        return VStack(alignment: .leading, spacing: 4) {
            if classChanges > 0 {
                Text(StartOfYearWording.classesHeading(
                    classes: StartOfYearWording.counted(classChanges, noun: plan.noun)
                ))
            }
            if pageChanges > 0 {
                Text(StartOfYearWording.pagesHeading(pages: StartOfYearWording.pages(pageChanges)))
            }
        }
        .fixedSize(horizontal: false, vertical: true)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("startOfYearPlanSummary")
    }

    /// The table: Page, Folder and Why, every page going into draft — not
    /// capped, it scrolls inside itself past `tallestPlanTable`. No
    /// `selection:`: the rows are read, not chosen.
    func planTable(_ rows: [StartOfYearPlanRow]) -> some View {
        return Table(rows.sorted(using: planSortOrder), sortOrder: $planSortOrder) {
            TableColumn(AssistWording.menuPlanPageColumn, value: \.title) { (row: StartOfYearPlanRow) in
                Text(row.title)
                    .help(row.title)
            }
            // No largest width (#621): the width a teacher adds goes here.
            .width(min: 90)
            TableColumn(AssistWording.menuPlanFolderColumn, value: \.folder) { (row: StartOfYearPlanRow) in
                Text(row.folder)
                    .foregroundStyle(.secondary)
                    .help(row.folder)
            }
            .width(min: 60, max: 100)
            TableColumn(StartOfYearWording.reasonColumn, value: \.why) { (row: StartOfYearPlanRow) in
                // Two lines, so the longest reason reads whole; the tooltip
                // has it whole when a long title makes it longer still.
                Text(row.why)
                    .lineLimit(2)
                    .help(row.why)
            }
            // The rest of the width at 560: it carries the longest words.
            // Capped at 300 so that past it the width goes to Page; at 560
            // it is 254 either way, which the two-line rows rest on.
            .width(min: 220, ideal: 300, max: 300)
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .flexibleTableHeight(StartOfYearSheet.planTableHeight(for: rows))
        .accessibilityLabel(Text(AccessibilityNames.planTable))
        .accessibilityIdentifier("startOfYearPlanTable")
    }

    /// Everything the plan says under its lists, word for word as before, in
    /// the order a teacher must read it before Go (#589's fixes reviews, F1
    /// and R1): publishing from now on; the links left pointing at hidden
    /// pages (said only here, never after Go); the pages with no room for a
    /// key; already in draft; and what stays. `reportBottom` hears
    /// where the first three end, in the notes' own space, so a test can
    /// check they are inside the cap.
    @ViewBuilder
    static func planNotes(
        _ plan: StartOfYearPlan,
        first: String,
        reportBottom: ((String, CGFloat) -> Void)? = nil
    ) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(StartOfYearWording.publishingFromNowOn(noun: plan.noun.singular))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .onGeometryChange(for: CGFloat.self) { (proxy: GeometryProxy) in
                    return proxy.frame(in: .named("startOfYearPlanNotes")).maxY
                } action: { (bottom: CGFloat) in
                    reportBottom?("publishingFromNowOn", bottom)
                }
            if !plan.danglingSources.isEmpty {
                DisclosureGroup(StartOfYearWording.linksLeftHeading) {
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(plan.danglingSources, id: \.page.relativePath) { (source: StartOfYearDanglingSource) in
                            Text("• " + StartOfYearWording.linksLeftLine(
                                name: plan.name(of: source.page),
                                links: source.hiddenTargets.count == 1
                                    ? "1 link" : "\(source.hiddenTargets.count) links"
                            ))
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                .onGeometryChange(for: CGFloat.self) { (proxy: GeometryProxy) in
                    return proxy.frame(in: .named("startOfYearPlanNotes")).maxY
                } action: { (bottom: CGFloat) in
                    reportBottom?("linksLeftHeading", bottom)
                }
            }
            if !plan.publishPlan.noRoomForAKey.isEmpty {
                StatusColour.warning.sentence(AssistPublishPlan.sayingPagesWithNoRoomForAKey(plan.publishPlan.noRoomForAKey))
                    .fixedSize(horizontal: false, vertical: true)
                    .onGeometryChange(for: CGFloat.self) { (proxy: GeometryProxy) in
                        return proxy.frame(in: .named("startOfYearPlanNotes")).maxY
                    } action: { (bottom: CGFloat) in
                        reportBottom?("noRoomForAKey", bottom)
                    }
            }
            if plan.classesAlreadyInDraft > 0 {
                Text(StartOfYearWording.alreadyInDraft(
                    classes: StartOfYearWording.counted(plan.classesAlreadyInDraft, noun: plan.noun)
                ))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            }
            DisclosureGroup(StartOfYearWording.staysHeading(
                pages: StartOfYearWording.pages(1 + plan.firstClassPages.count + plan.keyLinksPages.count)
            )) {
                VStack(alignment: .leading, spacing: 4) {
                    Text("• " + StartOfYearWording.staysFirstClass(
                        first: first, pages: StartOfYearWording.pages(plan.firstClassPages.count)
                    ))
                    if !plan.keyLinksPages.isEmpty {
                        Text("• " + StartOfYearWording.staysKeyLinks(
                            pages: StartOfYearWording.pages(max(0, plan.keyLinksPages.count - 1))
                        ))
                    }
                    Text("• " + StartOfYearWording.staysEverythingElse)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .coordinateSpace(.named("startOfYearPlanNotes"))
    }

    @ViewBuilder
    var buttons: some View {
        HStack {
            DialogHelpButton(.startOfYear)
            Spacer()
            switch model.stage {
            case .ready(let plan), .saveStopped(_, let plan), .backupStopped(_, let plan), .leftPartWay(_, let plan),
                 .folderAway(let plan?):
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                Button(StartOfYearWording.goButton) {
                    Task { @MainActor in
                        await model.goAhead()
                    }
                }
                // Not the default (#987, D39, Russell's ruling Q-B on
                // #975): putting classes into draft takes them from students
                // at the next deploy, so it counts as able to lose work, and
                // a Return pressed under the sheet's own warning does
                // nothing. Buttons ▸ Role: "Don't assign the primary role to
                // a button that performs a destructive action, even if that
                // action is the most likely choice." Alerts: "If you want to
                // encourage people to read an alert and not just
                // automatically press Return to dismiss it, avoid making any
                // button the default button." Escape is still Cancel.
                .defaultButton(isEnabled: !plan.changesNothing, isTheDefault: false)
                .accessibilityIdentifier("startOfYearGo")
            case .reading, .working, .settled, .folderAway(nil):
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(true)
            case .versionsKept(let kept):
                VersionsKeptButtons(kept: kept, close: {
                    dismiss()
                })
            case .done:
                Button("Done") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            case .problem:
                Button("Done") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            }
        }
    }

    // MARK: - Functions

    /// The table's height: every row, up to `tallestPlanTable`, then it
    /// scrolls inside itself. A `Table` has no natural height, and its rows
    /// are not all one height here — a reason over `widestOneLineReason`
    /// takes two lines — so each row is counted at the height it will draw.
    static func planTableHeight(for rows: [StartOfYearPlanRow]) -> CGFloat {
        var height: CGFloat = ListTableMetrics.headerHeight + ListTableMetrics.borderAllowance
        if rows.isEmpty {
            height += ListTableMetrics.rowHeight
        }
        for row in rows {
            if reasonFitsOnOneLine(row.why) {
                height += ListTableMetrics.rowHeight
            } else {
                height += twoLineRowHeight
            }
            if height >= tallestPlanTable {
                return tallestPlanTable
            }
        }
        return height
    }

    /// The notes area's cap: `tallestPlanNotes`, plus whatever height the
    /// table leaves unused — all of it when there is no table — so the sheet's
    /// worst case is unchanged and a short plan shows its notes whole.
    static func notesCap(for rows: [StartOfYearPlanRow]) -> CGFloat {
        if rows.isEmpty {
            return tallestPlanNotes + tallestPlanTable
        }
        return tallestPlanNotes + tallestPlanTable - planTableHeight(for: rows)
    }

    /// Whether a reason fits on one line of the Why column.
    static func reasonFitsOnOneLine(_ why: String) -> Bool {
        let font: NSFont = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        let width: CGFloat = (why as NSString).size(withAttributes: [.font: font]).width
        return width <= widestOneLineReason
    }
}

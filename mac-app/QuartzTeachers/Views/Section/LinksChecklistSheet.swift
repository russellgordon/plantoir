import SwiftUI
import Observation

/// Everything the links checklist shows and does, apart from the drawing — so
/// it can be tested without a window (`LinksChecklistTests`), the arrangement
/// `StartOfYearSheetModel` uses (#379).
@Observable
@MainActor
final class LinksChecklistSheetModel: Identifiable {

    // MARK: - Types

    enum Stage: Equatable {
        case choosing
        /// Publish was pressed and the safety copy is being saved (#912
        /// pm-8): Publish and Not Now are greyed, a small wheel turns.
        case savingACopy
        /// The copy is saved and the pages wait for the Undo list (#899
        /// mac-c): still greyed, the wheel still turning, no new words.
        case writing
        case done(LinksChecklistPublisher.Outcome)
        case problem(String)
        /// A page could not be saved and every page was put back (#1068):
        /// the ticks stand behind the alert that says so, and its Try Again
        /// presses Publish once more.
        case saveStopped(SaveThatStopped)
        /// The safety copy could not be saved (ruling 222.2): the same, and
        /// Try Again saves the copy afresh.
        case backupStopped(BackupStopped)
        /// Only some of the pages were published (ruling 225.G2): Publish
        /// Pages' table and three buttons, in place of the list.
        case leftPartWay(ChangeLeftPartWay)
        /// Put Everything Back or Finish is at work: the table stays, its
        /// buttons greyed.
        case settling(ChangeLeftPartWay)
        /// One of them has worked, and another program's versions of several
        /// pages were kept (ruling 224.G1).
        case versionsKept(AnotherProgramChangedAPage)
    }

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int
    let workspaceURL: URL
    let offer: LinksChecklistOffer
    let occasion: LinksChecklistGate.Occasion

    /// The rows still worth offering — checked against the pages as they are
    /// now, not as the build found them.
    let rows: [LinksChecklistOffer.Row]

    /// How many pages each class row would bring if ticked, by place — the
    /// pages its publish would change because it links them (#398: from the
    /// planner Publish uses, so it is the trail's "bringing N more").
    let broughtByClass: [String: Int]

    /// The ROWS each class row would bring if ticked, by place, in the
    /// sheet's order (#398). Worked out once, when the sheet opens.
    let broughtRowsByClass: [String: [String]]

    /// How the sheet names pages — #362's builder, over the whole section
    /// (#385).
    let naming: LinksChecklistNaming

    /// The places whose OWN tick is on right now. What is shown ticked, and
    /// published, is `going` (#385) and, since #398, `comingWith`.
    var ticked: Set<String> {
        didSet {
            workOutWhatIsShown()
        }
    }

    /// The rows that go on their own account: written by Publish
    /// (`linksChecklist.followingARow`). Worked out once per change of
    /// `ticked`, never per row per redraw: the view asks for it several times
    /// for every row, and each answer is a pass over every row — ~11.8 s for
    /// one redraw of a 461-row sheet in Debug when it was worked out on every
    /// access (#398 implementation review, finding 1).
    private(set) var going: Set<String> = []

    /// The rows a ticked class brings, each with that class's place — shown
    /// ticked and disabled, "comes with …" (#398,
    /// `linksChecklist.comingWithAClass`). Worked out with `going`.
    private(set) var comingWith: [String: String] = [:]

    /// The rows shown ticked: those that go and those a ticked class brings.
    /// Worked out with `going`.
    private(set) var shownTicked: Set<String> = []

    private(set) var stage: Stage = .choosing

    /// The last stop, for the alert over the sheet; nil once tried again.
    private(set) var stoppedChange: StoppedChange?

    /// The safety copy the last press saved, which Try Again uses (#1068).
    private var copyOfTheStoppedPress: URL?

    /// A safety copy saved before another change finished, which the next
    /// press saves a new one in place of (`theCopyOfTheCourse`).
    private var copyToReplace: URL?

    /// A change left part way is up, in the table or, for one page alone, in
    /// the alert over the list, and none of its buttons has been pressed.
    private var waitsForAnAnswer: Bool = false

    /// The sheet has gone from the screen, so nothing more can be asked in it.
    private(set) var sheetHasGone: Bool = false

    /// The last press found the working folder away, so the next is its Try
    /// Again and may use the copy an earlier press saved (#1068).
    private var theFolderWasAway: Bool = false

    /// Publish's press, through the wait every sheet's button uses (#899
    /// mac-c, the review's LOW 4), so a quit waits for the pages as it
    /// waits for a Save in hand (`ButtonWaitsForTheList.waitForEveryPress`).
    /// The stages still say what is greyed and which wheel turns.
    let publishWait: ButtonWaitsForTheList = ButtonWaitsForTheList()

    // MARK: - Computed properties

    /// Whether the safety copy is being saved just now: Publish and Not Now
    /// are greyed while it is (#912 pm-8).
    var isSavingACopy: Bool {
        return stage == .savingACopy
    }

    /// Whether a press is under way, the copy or the pages, or a button of
    /// the table: everything that could be pressed is greyed throughout (#899
    /// mac-c).
    var isWaitingForThePress: Bool {
        switch stage {
        case .savingACopy, .writing, .settling:
            return true
        case .choosing, .done, .problem, .saveStopped, .backupStopped, .leftPartWay, .versionsKept:
            return false
        }
    }

    /// The change left part way that the sheet is saying: in its table, or in
    /// the alert for one page alone. Nil when it says no such thing.
    private var leftPartWay: ChangeLeftPartWay? {
        if case .leftPartWay(let left) = stage {
            return left
        }
        return stoppedChange?.leftPartWay
    }

    var id: String {
        return "\(course.code)-section\(sectionNumber)-\(offer.buildId ?? "offer")"
    }

    /// The course's own word for a class (#1031).
    var noun: ClassNoun {
        return course.configuration.classNoun
    }

    /// Whether it opens on a sentence instead of a list, which a folder that
    /// has just gone would make it do (#1068).
    var hasNothingToList: Bool {
        if case .problem = stage {
            return true
        }
        return false
    }

    var title: String {
        switch stage {
        case .leftPartWay(let left), .settling(let left):
            return left.title
        case .versionsKept(let kept):
            return kept.title
        case .choosing, .savingACopy, .writing, .done, .problem, .saveStopped, .backupStopped:
            return LinksChecklistWording.sheetTitle(course: course.displayCode, section: String(sectionNumber))
        }
    }

    var fromAClassRows: [LinksChecklistOffer.Row] {
        return rowsIn(.fromAClass)
    }

    var otherRows: [LinksChecklistOffer.Row] {
        return rowsIn(.notReachedByAClass)
    }

    var classRows: [LinksChecklistOffer.Row] {
        return rowsIn(.aClass)
    }

    var publishButtonTitle: String {
        let count: Int = shownTicked.count
        if count == 0 {
            return LinksChecklistWording.publishNothingTicked
        }
        return LinksChecklistWording.publishButton(
            count: String(count), pages: LinksChecklistWording.pageWord(count)
        )
    }

    // MARK: - Initializer

    init(course: Course,
         sectionNumber: Int,
         workspaceURL: URL,
         offer: LinksChecklistOffer,
         answered: LinksChecklistAnswered?,
         occasion: LinksChecklistGate.Occasion,
         problem: String? = nil) {
        self.course = course
        self.sectionNumber = sectionNumber
        self.workspaceURL = workspaceURL
        self.offer = offer
        self.occasion = occasion
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL
        )
        let pages: [String: AssistSectionPage] = LinksChecklistPublisher.pagesByPlace(graph, in: course)
        let stillOffered: [LinksChecklistOffer.Row] = LinksChecklistPublisher.rowsStillOffered(offer, pages: pages)
        self.rows = stillOffered
        self.naming = LinksChecklistNaming(
            graph: graph, pagesByPlace: pages, rows: offer.rows,
            courseDirectoryURL: course.directoryURL, courseCode: course.code
        )
        var startingTicks: Set<String> = []
        for row in stillOffered {
            if LinksChecklistGate.startsTicked(row, answered: answered) {
                startingTicks.insert(row.place)
            }
        }
        let brings: LinksChecklistPublisher.ClassBrings = LinksChecklistPublisher.whatEachClassBrings(
            rows: stillOffered, graph: graph, pages: pages,
            classPages: ClassPages.list(forSection: sectionNumber, in: course),
            forSection: sectionNumber, in: course
        )
        self.broughtByClass = brings.counts
        self.broughtRowsByClass = brings.rows
        self.ticked = startingTicks
        // An initializer's assignment runs no `didSet`.
        workOutWhatIsShown()
        if let problem {
            stage = .problem(problem)
        } else if stillOffered.isEmpty {
            stage = .problem(LinksChecklistWording.nothingLeftToPublish)
        }
    }

    // MARK: - Functions

    /// Works out what goes, what comes with a ticked class, and what is
    /// shown ticked — once, for the whole sheet.
    private func workOutWhatIsShown() {
        let nowGoing: Set<String> = LinksChecklistGate.going(rows, ticked: ticked)
        let nowComingWith: [String: String] = LinksChecklistGate.comingWith(
            rows, going: nowGoing, brings: broughtRowsByClass
        )
        going = nowGoing
        comingWith = nowComingWith
        shownTicked = LinksChecklistGate.shownTicked(going: nowGoing, comingWith: nowComingWith)
    }

    func rowsIn(_ group: LinksChecklistOffer.Group) -> [LinksChecklistOffer.Row] {
        var found: [LinksChecklistOffer.Row] = []
        for row in rows where row.group == group {
            found.append(row)
        }
        return found
    }

    /// The rows listed under one heading, each with how far in it is shown:
    /// a row reached only through another is listed under it (#385).
    func shownRows(in group: LinksChecklistOffer.Group) -> [LinksChecklistGate.ShownRow] {
        var found: [LinksChecklistGate.ShownRow] = []
        for shown in LinksChecklistGate.shownOrder(rows) where shown.group == group {
            found.append(shown)
        }
        return found
    }

    /// True when the row comes under rows none of which is going: shown
    /// unticked, and it cannot be ticked until one of them is. Never true of
    /// a row a ticked class brings.
    func isLocked(_ row: LinksChecklistOffer.Row) -> Bool {
        return LinksChecklistGate.isLocked(row, going: going, comingWith: comingWith)
    }

    /// True when the row's checkbox cannot be changed: it is locked, or a
    /// ticked class brings it (#398).
    func isDisabled(_ row: LinksChecklistOffer.Row) -> Bool {
        return isLocked(row) || comingWith[row.place] != nil
    }

    /// What the row is called: the page's title, with its folder when another
    /// page in the section has the same title (#385).
    func rowTitle(for row: LinksChecklistOffer.Row) -> String {
        return naming.rowTitle(of: row)
    }

    /// What a row says under its title: what date it will have, or why it
    /// starts unticked, and where it is linked from.
    func secondLine(for row: LinksChecklistOffer.Row) -> String {
        var parts: [String] = []
        if row.group == .aClass {
            parts.append(LinksChecklistWording.classRow(noun: noun))
            if going.contains(row.place), let count = broughtByClass[row.place], count > 0 {
                parts.append(LinksChecklistWording.comesWith(
                    count: String(count), pages: LinksChecklistWording.pageWord(count)
                ))
            }
            return parts.joined(separator: " · ")
        }
        if let classPlace = comingWith[row.place] {
            // A ticked class brings it (#398): say so, then only where it is
            // linked from. Not the date line — the class's date wins (F2) —
            // not firstUsedIn, and not "goes when that page goes", which the
            // class has overruled.
            parts.append(LinksChecklistWording.comesWithAClass(name: naming.name(ofPlace: classPlace), noun: noun))
            if let linked = linkedFromPart(for: row) {
                parts.append(linked)
            }
            return parts.joined(separator: " · ")
        }
        if let firstUsedIn = row.firstUsedIn, !ticked.contains(row.place) {
            parts.append(LinksChecklistWording.firstUsedIn(name: naming.name(ofPlace: firstUsedIn), noun: noun))
        } else {
            parts.append(dateLine(for: row))
        }
        if let first = row.dependsOn.first {
            // Reached only through other rows (#385): say which, and that it
            // goes with them, instead of every page that links it.
            let name: String = naming.name(ofPlace: first)
            let more: Int = row.dependsOn.count - 1
            if more == 0 {
                parts.append(LinksChecklistWording.linkedFromRow(name: name))
            } else {
                parts.append(LinksChecklistWording.linkedFromSeveralRows(
                    name: name, count: String(more), pages: LinksChecklistWording.pageWord(more)
                ))
            }
        } else if let linked = linkedFromPart(for: row) {
            parts.append(linked)
        }
        return parts.joined(separator: " · ")
    }

    /// Where the row is linked from, plainly — every page that links it.
    func linkedFromPart(for row: LinksChecklistOffer.Row) -> String? {
        guard let first = row.linkedFrom.first else {
            return nil
        }
        let name: String = naming.name(ofPlace: first)
        if row.linkedFrom.count == 1 {
            return LinksChecklistWording.linkedFrom(name: name)
        }
        return LinksChecklistWording.linkedFromSeveral(
            name: name, count: String(row.linkedFrom.count - 1)
        )
    }

    func dateLine(for row: LinksChecklistOffer.Row) -> String {
        let claimant: String = naming.name(ofPlace: row.claimedBy ?? "")
        switch row.why {
        case .dated:
            return LinksChecklistWording.datedLike(name: claimant)
        case .datedByTheBuild:
            return LinksChecklistWording.alreadyDatedLike(name: claimant)
        case .datedAsTheFirstClass:
            return LinksChecklistWording.datedAsTheFirstClass(
                name: naming.name(ofPlace: offer.firstClassPlace ?? ""), noun: noun
            )
        case .keepsItsDate:
            return LinksChecklistWording.keepsItsDate
        case .structuralNeverDated, .noClassToDateFrom, .classNeverDated:
            return LinksChecklistWording.keepsTheDateItHas
        }
    }

    /// Shows whether the row is SHOWN ticked — it goes, or a ticked class
    /// brings it (#398); changes only its OWN tick (#385), and not even that
    /// while a ticked class brings it.
    func binding(for row: LinksChecklistOffer.Row) -> Binding<Bool> {
        return Binding(
            get: { [weak self] in
                return self?.shownTicked.contains(row.place) ?? false
            },
            set: { [weak self] isOn in
                guard let self else {
                    return
                }
                self.ticked = LinksChecklistGate.toggled(
                    self.ticked, place: row.place, isOn: isOn, comingWith: self.comingWith
                )
            }
        )
    }

    /// Whether Publish, or Try Again after a page or the safety copy could not
    /// be saved, can be pressed now.
    private var canPublish: Bool {
        switch stage {
        case .choosing, .saveStopped, .backupStopped:
            return true
        case .savingACopy, .writing, .done, .problem, .leftPartWay, .settling, .versionsKept:
            return false
        }
    }

    /// Press Publish. Only from the choosing stage, or as Try Again: a second press while
    /// the copy is saved or the pages wait does nothing (the pm-8 review,
    /// LOW 2). Once the copy is saved the stage is `.writing` while the
    /// pages' step waits for the Undo list off the main actor (#899 mac-c).
    /// The press runs through `publishWait`, so a quit waits for it.
    func publish() async {
        guard canPublish else {
            return
        }
        // Begun afresh, the press saves its own copy; Try Again uses the last (#1068).
        if stage == .choosing && !theFolderWasAway {
            copyOfTheStoppedPress = nil
        }
        theFolderWasAway = false
        stoppedChange = nil
        // Before the copy, which would make the folder anew where it was.
        if let away = FolderThatIsAway.look(atPath: workspaceURL.path) {
            say(away)
            return
        }
        stage = .savingACopy
        let press: Task<Void, Never>? = publishWait.start { () async -> Void in
            await self.publishTheTicked()
        }
        await press?.value
    }

    /// The working folder is away (#1068, ruling 225.5): the list stays, with
    /// its ticks, for Try Again.
    private func say(_ away: FolderThatIsAway) {
        stage = .choosing
        theFolderWasAway = true
        stoppedChange = StoppedChange.theFolderIsAway(away)
    }

    /// Publish's work: the copy, then the pages, then the stage it came to.
    private func publishTheTicked() async {
        let result: LinksChecklistPublisher.Result = await LinksChecklistPublisher.publish(
            offer: LinksChecklistOffer(
                course: offer.course, section: offer.section, buildId: offer.buildId,
                firstClassPlace: offer.firstClassPlace, rows: rows
            ),
            ticked: ticked, course: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL,
            shownComingWith: Set(comingWith.keys),
            copyAlreadySaved: copyOfTheStoppedPress,
            copyToReplace: copyToReplace,
            whenTheCopyIsSaved: { (copy: URL) -> Void in
                self.copyOfTheStoppedPress = copy
                self.copyToReplace = nil
                self.stage = .writing
            }
        )
        switch result {
        case .published(let outcome):
            stage = .done(outcome)
        case .refused(let sentence):
            if let away = FolderThatIsAway.look(atPath: workspaceURL.path) {
                say(away)
                return
            }
            stage = .problem(sentence)
        case .saveStopped(let stopped):
            if stopped.isForAnotherChange {
                // It does not hold the other change, so Try Again saves a new one in its place.
                copyToReplace = copyOfTheStoppedPress
                copyOfTheStoppedPress = nil
            }
            stage = .saveStopped(stopped)
            stoppedChange = StoppedChange(stopped)
        case .backupStopped(let stopped):
            copyOfTheStoppedPress = nil
            stage = .backupStopped(stopped)
            stoppedChange = StoppedChange(stopped)
        case .leftPartWay(let left):
            say(left)
        }
    }

    /// Only some of the pages were published: the table, or for one page
    /// alone the alert over the list. With the sheet gone already nobody can
    /// answer: Not Now.
    private func say(_ left: ChangeLeftPartWay) {
        guard !sheetHasGone else {
            ChangesLeftPartWay.shared.notNow(left)
            return
        }
        waitsForAnAnswer = true
        if left.isSaidInATable {
            stage = .leftPartWay(left)
        } else {
            stage = .choosing
            stoppedChange = StoppedChange(left)
        }
    }

    /// Not Now, at the table or as the sheet goes: the section's banner
    /// stands, and Plantoir keeps trying. Once only, and nothing when another
    /// button was pressed.
    func leaveItPartWay() {
        guard waitsForAnAnswer, let left = leftPartWay else {
            return
        }
        waitsForAnAnswer = false
        ChangesLeftPartWay.shared.notNow(left)
    }

    /// The alert does its own Not Now, so the sheet going after it is not
    /// another.
    func theAlertWasLeft() {
        waitsForAnAnswer = false
    }

    /// The sheet has gone. Without a button pressed, that is Not Now.
    func theSheetWentAway() {
        sheetHasGone = true
        leaveItPartWay()
    }

    /// Put Everything Back or Finish. True once it has worked, with nothing
    /// more to say; otherwise what there is to say is said.
    func settle(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async -> Bool {
        stoppedChange = nil
        waitsForAnAnswer = false
        stage = left.isSaidInATable ? .settling(left) : .writing
        let stillLeft: ChangeLeftPartWay?
        if wish == .everythingMade {
            stillLeft = await ChangesLeftPartWay.shared.finish(left)
        } else {
            stillLeft = await ChangesLeftPartWay.shared.putEverythingBack(left)
        }
        guard let stillLeft else {
            return true
        }
        if let kept = stillLeft.anotherProgramsVersion {
            if kept.isSaidInATable {
                stage = .versionsKept(kept)
            } else {
                stage = .choosing
                stoppedChange = StoppedChange(kept)
            }
            return false
        }
        if stillLeft.wasPutBackElsewhere {
            stage = .saveStopped(stillLeft.notMade)
            stoppedChange = StoppedChange(stillLeft.notMade)
            return false
        }
        say(stillLeft)
        return false
    }

    /// Press Not Now: nothing is published and nothing is answered.
    func notNow() {
        LinksChecklistPublisher.noteNotNow(count: rows.count, course: course, sectionNumber: sectionNumber)
    }

    /// The list a press opens, from the band's Review… or the section's menu
    /// (#991), or nil when the last build offered nothing. An offer older than
    /// the course's newest change may be wrong, so the list says a preview is
    /// needed first rather than showing it (plan review, finding 15).
    static func opened(
        _ occasion: LinksChecklistGate.Occasion, course: Course, sectionNumber: Int, workspaceURL: URL
    ) -> LinksChecklistSheetModel? {
        guard let read = LinksChecklistOffer.read(courseDirectory: course.directoryURL, section: sectionNumber) else {
            return nil
        }
        let answered: LinksChecklistAnswered? = LinksChecklistAnswered.read(
            courseDirectory: course.directoryURL, section: sectionNumber
        )
        var problem: String? = nil
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspaceURL.path, courseCode: course.code) {
            problem = CourseActivity.folderRenameIsUnderWay(course: course.displayCode)
        } else if CourseActivity.courseIsBeingDeployedAtThePress(folderPath: workspaceURL.path, courseCode: course.code) {
            problem = LinksChecklistWording.deployUnderWay(course: course.displayCode)
        } else if !LinksChecklistGate.isFresh(
            writtenAt: read.writtenAt, newestContentChange: BuildFreshness.newestContentDate(course: course)
        ) {
            problem = LinksChecklistWording.needsAPreviewFirst(
                course: course.displayCode, section: String(sectionNumber)
            )
        }
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL,
            offer: read.offer, answered: answered, occasion: occasion, problem: problem
        )
        if problem == nil && !model.rows.isEmpty {
            ActivityTrail.note(
                .linksChecklistOffered,
                LinksChecklistPublisher.offeredLine(model: model),
                course: course.code, section: sectionNumber
            )
        }
        return model
    }
}

/// The links checklist (#379): hidden pages that links on visible pages lead
/// to, each with a checkbox, grouped the way the build found them. Replaces
/// #333's alert, which had only OK.
struct LinksChecklistSheet: View {

    // MARK: - Stored properties

    @State var model: LinksChecklistSheetModel

    /// Called after Publish wrote something, so the window can refresh its
    /// " — Edited" marker.
    var onPublished: () -> Void = {
    }

    @Environment(\.dismiss) var dismiss

    /// How far in a row listed under another is drawn, per level. Capped at
    /// three levels so a long chain cannot push the text off the sheet.
    static let indentPerLevel: CGFloat = 18

    // MARK: - Computed properties

    /// The same cap Copy a Page's checklist uses (#365), and for the same
    /// reason: a sheet that grows without limit puts its buttons off the
    /// bottom of the screen. 100 rows measure within 620 pt
    /// (`LinksChecklistSheetSizeTests`).
    static var tallestList: CGFloat {
        return 380
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            content
            // Help leads the row at every stage.
            HStack {
                DialogHelpButton(.linksChecklist)
                buttons
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(model.title)
        .frame(width: 560)
        .fixedSize(horizontal: false, vertical: true)
        .stoppedChangeAlert(model.stoppedChange, leave: {
            model.theAlertWasLeft()
            dismiss()
        }, tryAgain: {
            publish()
        }, settle: { (left: ChangeLeftPartWay, wish: UndoSettleWish) in
            settle(left, wish)
        })
        // With Not Now greyed, Escape would still close the sheet by itself.
        .interactiveDismissDisabled(model.isWaitingForThePress)
        // The table, or the alert for one page alone, gone without an answer
        // is Not Now.
        .modifier(ToldWhenItsSheetGoes(stage: model.stage, theSheetWentAway: model.theSheetWentAway))
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("linksChecklistSheet")
        .task {
            // Publish and Not Now each make a step on the main actor: the
            // list is read off it now, while the teacher reads the sheet, so
            // that step reads on from here (#899, ruling 8 on U1's third
            // round; the first review of U3a, LOW 6).
            await JournaledStep.readTheListAhead(forWorkingFolderAt: model.course.workingFolderURL)
        }
    }

    // MARK: - Parts

    @ViewBuilder
    var content: some View {
        switch model.stage {
        case .choosing, .savingACopy, .writing, .saveStopped, .backupStopped:
            Text(LinksChecklistWording.intro)
                .fixedSize(horizontal: false, vertical: true)
            CappedScrollArea(cap: LinksChecklistSheet.tallestList) {
                VStack(alignment: .leading, spacing: 10) {
                    group(LinksChecklistWording.fromAClassHeading(noun: model.noun), rows: model.shownRows(in: .fromAClass))
                    group(LinksChecklistWording.notReachedHeading, rows: model.shownRows(in: .notReachedByAClass))
                    group(LinksChecklistWording.classesHeading(noun: model.noun), rows: model.shownRows(in: .aClass))
                }
            }
            // The ticks were taken when Publish was pressed.
            .disabled(model.isWaitingForThePress)
            if !model.classRows.isEmpty {
                Text(LinksChecklistWording.frontPageStaysPut(noun: model.noun))
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Text(LinksChecklistWording.nothingChangesUntilYouDeploy)
                .foregroundStyle(.secondary)
        case .done(let outcome):
            let count: Int = outcome.publishedPlaces.count
            Text(LinksChecklistWording.published(count: String(count), pages: LinksChecklistWording.pageWord(count)))
                .fixedSize(horizontal: false, vertical: true)
            ForEach(outcome.changedSince, id: \.self) { name in
                StatusColour.warning.sentence(LinksChecklistWording.pageChangedSince(name: name))
                    .fixedSize(horizontal: false, vertical: true)
            }
            if !outcome.declined.isEmpty {
                StatusColour.warning.sentence(AssistPublishPlan.sayingPagesWithNoRoomForAKey(named: outcome.declined))
                    .fixedSize(horizontal: false, vertical: true)
            }
        case .problem(let sentence):
            Text(sentence)
                .fixedSize(horizontal: false, vertical: true)
        case .leftPartWay(let left), .settling(let left):
            ChangeLeftPartWayStep(change: left)
        case .versionsKept(let kept):
            VersionsKeptStep(kept: kept)
        }
    }

    @ViewBuilder
    func group(_ heading: String, rows: [LinksChecklistGate.ShownRow]) -> some View {
        if !rows.isEmpty {
            VStack(alignment: .leading, spacing: 4) {
                Text(heading)
                    .font(.subheadline.weight(.semibold))
                ForEach(rows, id: \.row.place) { shown in
                    let row: LinksChecklistOffer.Row = shown.row
                    Toggle(isOn: model.binding(for: row)) {
                        VStack(alignment: .leading, spacing: 1) {
                            Text(model.rowTitle(for: row))
                            Text(model.secondLine(for: row))
                                .font(.caption)
                                .foregroundStyle(.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                    .disabled(model.isDisabled(row))
                    .padding(.leading, CGFloat(min(shown.depth, 3)) * LinksChecklistSheet.indentPerLevel)
                    // On the control, never its label: see `CopyPageChecklist.row`.
                    .accessibilityLabel(model.rowTitle(for: row))
                    .accessibilityValue(model.secondLine(for: row))
                    .accessibilityIdentifier("linksChecklistRow-\(row.place)")
                }
            }
        }
    }

    @ViewBuilder
    var buttons: some View {
        switch model.stage {
        case .leftPartWay(let left), .settling(let left):
            ChangeLeftPartWayButtons(
                isWorking: model.isWaitingForThePress,
                notNow: {
                    model.leaveItPartWay()
                    dismiss()
                },
                putEverythingBack: {
                    settle(left, .everythingBack)
                },
                finish: {
                    settle(left, .everythingMade)
                }
            )
        case .versionsKept(let kept):
            VersionsKeptButtons(kept: kept, close: {
                dismiss()
            })
        case .choosing, .savingACopy, .writing, .saveStopped, .backupStopped, .done, .problem:
            listButtons
        }
    }

    /// The list's own buttons, and Done under what a press said.
    var listButtons: some View {
        HStack {
            Spacer()
            switch model.stage {
            case .choosing, .savingACopy, .writing, .saveStopped, .backupStopped:
                // A small wheel beside the buttons while the safety copy is
                // saved (#912 pm-8; HIG, Progress indicators: a spinner "next
                // to a specific control, such as a button"; "Avoid labeling a
                // spinning progress indicator", so its name is spoken only).
                if model.isSavingACopy {
                    ProgressView()
                        .controlSize(.small)
                        .accessibilityLabel(Text(LinksChecklistWording.wheel))
                        .accessibilityIdentifier("linksChecklistSavingACopy")
                } else if model.stage == .writing {
                    // The same wheel while the pages wait for the Undo list
                    // (#899 mac-c), unspoken as every waiting button's is
                    // (`GreyedWithASpinnerWhileWaiting`): no new words.
                    ProgressView()
                        .controlSize(.small)
                        .accessibilityHidden(true)
                        .accessibilityIdentifier("waitingForTheListSpinner")
                }
                Button(LinksChecklistWording.notNow, role: .cancel) {
                    model.notNow()
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(model.isWaitingForThePress)
                .accessibilityIdentifier("linksChecklistNotNow")
                Button(model.publishButtonTitle) {
                    publish()
                }
                .defaultButton(isEnabled: !model.shownTicked.isEmpty && !model.isWaitingForThePress)
                .accessibilityIdentifier("linksChecklistPublish")
            case .done, .problem:
                Button("Done") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            case .leftPartWay, .settling, .versionsKept:
                EmptyView()
            }
        }
    }

    // MARK: - Functions

    /// Publish's press, and the alert's Try Again.
    func publish() {
        Task { @MainActor in
            await model.publish()
            onPublished()
        }
    }

    /// Put Everything Back or Finish; the sheet goes once it has worked.
    func settle(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) {
        Task { @MainActor in
            if await model.settle(left, wish) {
                dismiss()
            }
        }
    }
}

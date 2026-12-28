import Foundation
import Observation

/// What a teacher reads when only some of a change was made and Plantoir
/// could not put it back by itself (#1068; page four, drawings 25b, 25c and
/// 26b): what is done, what is not, the likely cause, and the ways out.
/// `shared-rules.json` → `undo.savesOfSeveralPages.whenPuttingBackFails`.
nonisolated struct ChangeLeftPartWay: Equatable, Sendable, Identifiable {

    // MARK: - Types

    /// One row under the title. The pages are counted, never named: which
    /// they are is the table's (`pageRows`).
    struct Row: Equatable, Sendable {

        // MARK: - Types

        enum Says: Equatable, Sendable {
            case count(Int)
            case words(String)
        }

        // MARK: - Stored properties

        let label: String
        let says: Says

        // MARK: - Computed properties

        var value: String {
            switch says {
            case .count(let number):
                return StartOfYearWording.pages(number)
            case .words(let words):
                return words
            }
        }
    }

    /// One line the change's own maker writes on the activity trail once the
    /// whole change is made.
    struct TrailLine: Equatable, Sendable {

        // MARK: - Stored properties

        let event: ActivityTrail.Event
        let says: String
        let course: String
        let section: Int

        // MARK: - Functions

        @MainActor
        func write() {
            ActivityTrail.note(event, says, course: course, section: section)
        }
    }

    /// The words, retyped from the contract and pinned key by key
    /// (`ChangeLeftPartWayTests`).
    enum Wording {

        // MARK: - Stored properties

        static let canPutBackOrFinish: String = "Plantoir can put everything back as it was, or finish the job."
        static let published: String = "Published"
        static let hidden: String = "Hidden"
        static let pageColumn: String = "Page"
        static let nowColumn: String = "Now"
        static let onlySomeTickedPublished: String = "Only some of the pages you ticked were published."
        static let onlySomeTickedHidden: String = "Only some of the pages you ticked were hidden."
        static let onlySomeNamedPublished: String = "Only some of the pages you named were published."
        static let onlySomeNamedHidden: String = "Only some of the pages you named were hidden."
        static let onlyPartlyDuplicated: String = "The page was only partly duplicated."

        /// `curriculumRules.connectionForms.courseChange.leftPartWay.titles`.
        static let onlySomeConnectionsFolded: String =
            "Only some of the curriculum connections were folded into a box."
        static let onlySomeConnectionsListed: String =
            "Only some of the curriculum connections were listed in full."
        static let done: String = "Done"
        static let stillToDo: String = "Still to do"
        static let likelyCause: String = "Likely cause"
        static let driveOrAnotherProgram: String = "The drive was disconnected, or another program changed a page"
        static let driveDisconnected: String = "The drive was disconnected"
        static let notNowButton: String = "Not Now"
        static let putEverythingBackButton: String = "Put Everything Back"
        static let finishButton: String = "Finish"

        // MARK: - Functions

        static func onlySomePublished(_ what: String) -> String {
            return "Only some of \(what) was published."
        }

        static func onlySomeHidden(_ what: String) -> String {
            return "Only some of \(what) was hidden."
        }

        /// At Deploy (ruling 226.1).
        static func onlySomeUntickedHidden(nouns: String) -> String {
            return "Only some of the \(nouns) you unticked were hidden."
        }

        static func couldNotFinishPublishing(_ page: String) -> String {
            return "Plantoir could not finish publishing “\(page)”."
        }

        static func couldNotFinishHiding(_ page: String) -> String {
            return "Plantoir could not finish hiding “\(page)”."
        }

        static func onlyPartlyReady(course: String, section: String) -> String {
            return "\(course) Section \(section) is only partly ready for the start of the year."
        }

        static func roomOnlyPartlyMade(nouns: String) -> String {
            return "Room was only partly made for \(nouns)."
        }

        static func onlySomeReDated(nouns: String) -> String {
            return "Only some of the \(nouns) were re-dated."
        }

        static func onlyPartlyAdded(noun: String) -> String {
            return "The \(noun) was only partly added."
        }

        static func severalOnlyPartlyAdded(nouns: String) -> String {
            return "The \(nouns) were only partly added."
        }
    }

    // MARK: - Stored properties

    private(set) var title: String

    /// What is done and what is not, then the likely cause.
    let rows: [Row]

    /// The table of a publish or a hide (ruling 224.1): each page and what it
    /// is now, in the Finder's order over the whole table. Of two pages of
    /// one name, the finished one is first. Empty for any other change, and
    /// for one page alone.
    let pageRows: [PageListRow]

    /// The step itself, which Put Everything Back and Finish settle.
    let left: UndoLeftPartWay

    /// What was asked for.
    private let change: SaveThatStopped.Change

    /// The course's word for its class pages.
    private let noun: ClassNoun

    /// The change stopped this section's preview first, and it is owed a
    /// start once the teacher has answered.
    var previewWasStopped: Bool = false

    /// What the trail is still to say of the change (`activityTrail.
    /// mustRecord`): written when Finish has worked, whichever button it was,
    /// and never when everything is put back. Empty for a change whose trail
    /// line is written when it stops.
    var linesOnceFinished: [TrailLine] = []

    /// Finish found every page put back already, by another window opening the
    /// working folder say: nothing was made, and nothing is left to finish.
    var wasPutBackElsewhere: Bool = false

    /// Put Everything Back or Finish has worked, so nothing is left part way,
    /// and another program's version of a page was kept: said once, by
    /// whoever pressed the button (ruling 223.9).
    var anotherProgramsVersion: AnotherProgramChangedAPage?

    // MARK: - Computed properties

    var id: String {
        return left.key
    }

    /// What is true once `wasPutBackElsewhere`: the ordinary stop, whose Try
    /// Again makes the change from the start.
    var notMade: SaveThatStopped {
        return SaveThatStopped(title: change.title(noun: noun), row: nil)
    }

    /// What the alert says under the title, a paragraph each. Without the
    /// counts when there is a table, which says each page (ruling 224.1).
    var paragraphsUnderTheTitle: [String] {
        var paragraphs: [String] = [Wording.canPutBackOrFinish]
        for row in rows {
            if case .count = row.says, isSaidInATable {
                continue
            }
            paragraphs.append("\(row.label): \(row.value)")
        }
        return paragraphs
    }

    /// Whether the pages are said in a table, a step of the sheet, rather
    /// than counted in the alert.
    var isSaidInATable: Bool {
        return !pageRows.isEmpty
    }

    /// The rows under that table: the likely cause.
    var factsUnderTheTable: [FactsQuestionRow] {
        var facts: [FactsQuestionRow] = []
        for row in rows {
            if case .words(let words) = row.says {
                facts.append(FactsQuestionRow(label: row.label, value: words))
            }
        }
        return facts
    }

    /// The same facts for an assistant, which has no table: the pages are
    /// counted (ruling 225.8). An outside one is not told that
    /// Plantoir can still put them right: its change has no list to do it from.
    var asSentences: String {
        var said: String = title
        if !left.isOnAListOfItsOwn {
            said += " " + Wording.canPutBackOrFinish
        }
        for row in rows {
            said += " \(row.label): \(row.value)."
        }
        return said
    }

    /// The same change for the model, which reads the class form (#267).
    var inTheClassForm: ChangeLeftPartWay {
        var said: ChangeLeftPartWay = self
        said.title = ChangeLeftPartWay.title(of: change, noun: .class, pagesChanged: left.pagesChanged)
        return said
    }

    // MARK: - Initializer

    init(
        _ change: SaveThatStopped.Change, noun: ClassNoun,
        left: UndoLeftPartWay, standing: UndoLeftPartWay.Standing
    ) {
        let pagesChanged: [String] = left.pagesChanged
        self.title = ChangeLeftPartWay.title(of: change, noun: noun, pagesChanged: pagesChanged)
        self.change = change
        self.noun = noun
        self.left = left
        self.rows = ChangeLeftPartWay.rows(
            of: change, standing: standing, isOnePageAlone: pagesChanged.count == 1,
            anotherProgramWrote: !left.mayBePutBackSilently
        )
        self.pageRows = ChangeLeftPartWay.pageRows(
            of: change, standing: standing, isOnePageAlone: pagesChanged.count == 1
        )
    }

    // MARK: - Functions

    /// What to say for `error`, or nil when it is not a step left part way.
    /// `section` is nil for a change of the whole course.
    @MainActor
    static func from(_ error: Error, change: SaveThatStopped.Change, course: Course, section: Int?) -> ChangeLeftPartWay? {
        // The step this very error is about: an earlier one of the section may
        // still stand on its banner.
        guard case JournaledStepError.leftPartWay(_, _, let keptOriginals) = error,
              let left = UndoLeftPartWay.newest(
                  course: course.code, section: section, inWorkingFolderAt: course.workingFolderURL
              ), left.keptOriginalsNamed == keptOriginals else {
            return nil
        }
        return ChangeLeftPartWay(
            change, noun: course.configuration.classNoun, left: left, standing: left.standingAtTheStop
        )
    }

    /// Whether `error` says that some of the change was, or may have been,
    /// made: "Nothing was changed." is never said for it, even when the step
    /// cannot be found again to be put right (`from` nil).
    static func isSomeOfItMade(_ error: Error) -> Bool {
        switch error {
        case JournaledStepError.leftPartWay, JournaledStepError.couldNotFinish:
            return true
        default:
            return false
        }
    }

    /// The same change with its rows as the pages are now.
    func asItStandsNow() -> ChangeLeftPartWay {
        var now: ChangeLeftPartWay = ChangeLeftPartWay(change, noun: noun, left: left, standing: left.standingNow())
        now.linesOnceFinished = linesOnceFinished
        return now
    }

    /// `pagesChanged` are the pages the step changes, empty when it cannot be
    /// found again. For a publish or a hide they decide, not the pages asked
    /// for (`saidForNote`): one alone is named, and a class with a page it
    /// links to is two. One class unticked at Deploy is still named itself.
    static func title(of change: SaveThatStopped.Change, noun: ClassNoun, pagesChanged: [String] = []) -> String {
        switch change {
        case .published(let asked):
            if pagesChanged.count == 1, let page = pagesChanged.first {
                return Wording.couldNotFinishPublishing(page)
            }
            if asked.isAWholeUnit {
                return Wording.onlySomePublished(asked.what)
            }
            guard asked.isSeveral || pagesChanged.count > 1 else {
                return Wording.couldNotFinishPublishing(asked.what)
            }
            return asked.isWhatWasTicked ? Wording.onlySomeTickedPublished : Wording.onlySomeNamedPublished
        case .hidden(let asked):
            if pagesChanged.count == 1, let page = pagesChanged.first {
                return Wording.couldNotFinishHiding(page)
            }
            if asked.isAWholeUnit {
                return Wording.onlySomeHidden(asked.what)
            }
            if asked.isUntickedAtDeploy && !asked.isSeveral {
                // There is no "some" of one class (ruling 226.1), also when a
                // page it links to was to be hidden with it.
                return Wording.couldNotFinishHiding(asked.what)
            }
            guard asked.isSeveral || pagesChanged.count > 1 else {
                return Wording.couldNotFinishHiding(asked.what)
            }
            if asked.isUntickedAtDeploy {
                return Wording.onlySomeUntickedHidden(nouns: noun.plural)
            }
            return asked.isWhatWasTicked ? Wording.onlySomeTickedHidden : Wording.onlySomeNamedHidden
        case .madeReady(let course, let section):
            return Wording.onlyPartlyReady(course: course, section: String(section))
        case .duplicated:
            return Wording.onlyPartlyDuplicated
        case .madeRoom:
            return Wording.roomOnlyPartlyMade(nouns: noun.plural)
        case .reDated:
            return Wording.onlySomeReDated(nouns: noun.plural)
        case .added(let count):
            return count > 1
                ? Wording.severalOnlyPartlyAdded(nouns: noun.plural) : Wording.onlyPartlyAdded(noun: noun.singular)
        case .curriculumConnections(.folded):
            return Wording.onlySomeConnectionsFolded
        case .curriculumConnections(.listed):
            return Wording.onlySomeConnectionsListed
        }
    }

    /// One page alone, published or hidden, has its likely cause and no
    /// other row: its title names it (`rows.note`).
    static func rows(
        of change: SaveThatStopped.Change, standing: UndoLeftPartWay.Standing,
        isOnePageAlone: Bool = false, anotherProgramWrote: Bool = false
    ) -> [Row] {
        let labels: (done: String, stillToDo: String)? = nowLabels(of: change)
        if isOnePageAlone && labels != nil {
            let cause: String = anotherProgramWrote ? Wording.driveOrAnotherProgram : Wording.driveDisconnected
            return [Row(label: Wording.likelyCause, says: .words(cause))]
        }
        let doneCount: Int = pageNames(standing.done).count
        let stillToDoCount: Int = pageNames(standing.stillToDo).count
        var rows: [Row] = []
        if doneCount > 0 {
            rows.append(Row(label: labels?.done ?? Wording.done, says: .count(doneCount)))
        }
        if stillToDoCount > 0 {
            rows.append(Row(label: labels?.stillToDo ?? Wording.stillToDo, says: .count(stillToDoCount)))
        }
        rows.append(Row(label: Wording.likelyCause, says: .words(Wording.driveOrAnotherProgram)))
        return rows
    }

    /// The table's rows, or none for a change that has no table.
    private static func pageRows(
        of change: SaveThatStopped.Change, standing: UndoLeftPartWay.Standing, isOnePageAlone: Bool
    ) -> [PageListRow] {
        guard !isOnePageAlone, let labels = nowLabels(of: change) else {
            return []
        }
        var pages: [PageListRow] = []
        for name in pageNames(standing.done) {
            pages.append(PageListRow(position: pages.count, page: name, says: labels.done))
        }
        for name in pageNames(standing.stillToDo) {
            pages.append(PageListRow(position: pages.count, page: name, says: labels.stillToDo))
        }
        let inOrder: [PageListRow] = pages.sorted { (first: PageListRow, second: PageListRow) -> Bool in
            let order: ComparisonResult = first.page.localizedStandardCompare(second.page)
            if order == .orderedSame {
                return first.position < second.position
            }
            return order == .orderedAscending
        }
        var table: [PageListRow] = []
        for page in inOrder {
            table.append(PageListRow(position: table.count, page: page.page, says: page.says))
        }
        return table
    }

    /// What a page the step has done is now, and one still to do: for a
    /// publish or a hide. Nil for any other change, whose rows are Done and
    /// Still to do.
    private static func nowLabels(of change: SaveThatStopped.Change) -> (done: String, stillToDo: String)? {
        switch change {
        case .published:
            return (done: Wording.published, stillToDo: Wording.hidden)
        case .hidden:
            return (done: Wording.hidden, stillToDo: Wording.published)
        case .madeReady, .duplicated, .madeRoom, .reDated, .added, .curriculumConnections:
            return nil
        }
    }

    private static func pageNames(_ paths: [String]) -> [String] {
        var names: [String] = []
        for path in paths {
            if let name = SaveThatStopped.pageName(atPath: path) {
                names.append(name)
            }
        }
        return names
    }
}

/// Every change this app left part way and has not yet put right (drawing
/// 25c): the banner of each section, and of each course's page for a change of
/// the whole course (ruling 240.1), reads its own here, and until the teacher
/// presses one of its buttons Plantoir goes on trying to put everything back.
@Observable
@MainActor
final class ChangesLeftPartWay {

    // MARK: - Stored properties

    static let shared: ChangesLeftPartWay = ChangesLeftPartWay()

    private(set) var waiting: [ChangeLeftPartWay] = []

    /// The change one of whose buttons, or Plantoir's own try, is at work.
    private(set) var beingSettled: Set<String> = []

    /// How long between two tries: the pause is the point, the drive or the
    /// other program being given time (`banner.keepsTryingEverySeconds`).
    @ObservationIgnored
    var keepsTryingEvery: Duration = .seconds(30)

    @ObservationIgnored
    private var tries: [String: Task<Void, Never>] = [:]

    // MARK: - Functions

    /// The change the banner of this section says, the last one left first;
    /// with no section, the banner of the course's own page.
    func change(folderPath: String, courseCode: String, sectionNumber: Int?) -> ChangeLeftPartWay? {
        let folder: String = FolderIdentity.canonicalPath(folderPath)
        for change in waiting.reversed() {
            if change.left.course == courseCode && change.left.section == sectionNumber
                && FolderIdentity.canonicalPath(change.left.root.path) == folder {
                return change
            }
        }
        return nil
    }

    /// Whether the banner's two buttons can work now: not while the course is
    /// being deployed, and not while one of them is at work.
    func canBeSettledNow(_ change: ChangeLeftPartWay) -> Bool {
        return !beingSettled.contains(change.id)
            && !CourseActivity.coursePublishIsRunning(folderPath: change.left.root.path, courseCode: change.left.course)
    }

    /// Not Now: the banner stands, and Plantoir keeps trying.
    func notNow(_ change: ChangeLeftPartWay) {
        var kept: ChangeLeftPartWay = change
        startThePreviewOwed(&kept)
        forget(change.id)
        waiting.append(kept)
        tries[kept.id] = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                guard let pause = self?.keepsTryingEvery else {
                    return
                }
                try? await Task.sleep(for: pause)
                guard !Task.isCancelled, let self, self.waiting.contains(kept) else {
                    return
                }
                if self.canBeSettledNow(kept) {
                    // Out of `tries` meanwhile: a try that works forgets the
                    // change, which would cancel this very task before the
                    // section's preview is built again.
                    let thisTry: Task<Void, Never>? = self.tries.removeValue(forKey: kept.id)
                    let stillLeft: ChangeLeftPartWay? = await self.settle(kept, .everythingBack, silently: true)
                    if stillLeft != nil {
                        self.tries[kept.id] = thisTry
                    }
                }
            }
        }
    }

    /// Plantoir's own try, now rather than at the next pause: a new change of
    /// the same course may have put this one back on its way.
    func tryNow(_ change: ChangeLeftPartWay) async {
        if canBeSettledNow(change) {
            _ = await settle(change, .everythingBack, silently: true)
        }
    }

    /// Nil when every page is as it was before the command, with nothing to
    /// say; otherwise what to say: the change as it stands now, or, once it is
    /// put back, another program's version kept (`anotherProgramsVersion`).
    func putEverythingBack(_ change: ChangeLeftPartWay) async -> ChangeLeftPartWay? {
        return await settle(change, .everythingBack)
    }

    /// Nil when the change is wholly made, with nothing to say; otherwise
    /// what to say, as for `putEverythingBack`.
    ///
    /// `thePreviewFollows` is false at Deploy, which builds the site itself.
    func finish(_ change: ChangeLeftPartWay, thePreviewFollows: Bool = true) async -> ChangeLeftPartWay? {
        return await settle(change, .everythingMade, thePreviewFollows: thePreviewFollows)
    }

    /// `silently` is Plantoir's own try behind the banner: it leaves the
    /// change alone while another program's version is beside a page, since
    /// nobody pressed anything to be told of it (`banner.note`).
    private func settle(
        _ change: ChangeLeftPartWay, _ wish: UndoSettleWish, silently: Bool = false, thePreviewFollows: Bool = true
    ) async -> ChangeLeftPartWay? {
        let folderPath: String = change.left.root.path
        if CourseActivity.courseIsBeingDeployedAtThePress(folderPath: folderPath, courseCode: change.left.course) {
            return change
        }
        guard !beingSettled.contains(change.id) else {
            return change
        }
        beingSettled.insert(change.id)
        let lease: UndoStepLease = UndoStepLease(
            folderPath: folderPath, courseCode: change.left.course, section: change.left.section
        )
        CourseActivity.beginUndoMove(lease)
        let versionsKept: [UndoKeptVersion]? = await change.left.settleOffTheMainActor(wish, silently: silently)
        CourseActivity.endUndoMove(lease)
        beingSettled.remove(change.id)
        guard let versionsKept else {
            var now: ChangeLeftPartWay = change.asItStandsNow()
            now.previewWasStopped = change.previewWasStopped
            return now
        }
        change.left.forget()
        forget(change.id)
        var nothingWasMade: Bool = false
        if wish == .everythingMade {
            let standing: UndoLeftPartWay.Standing = change.left.standingNow()
            nothingWasMade = standing.done.isEmpty && !standing.stillToDo.isEmpty
            if !nothingWasMade {
                for line in change.linesOnceFinished {
                    line.write()
                }
            }
        }
        if change.left.section == nil {
            showTheSettingsAsTheyAreNow(change)
        }
        if thePreviewFollows {
            await showTheSectionAsItIsNow(change)
        }
        if let said = AnotherProgramChangedAPage(keptAfterAButton: versionsKept) {
            var settled: ChangeLeftPartWay = change
            settled.anotherProgramsVersion = said
            return settled
        }
        if nothingWasMade {
            var nothingMade: ChangeLeftPartWay = change
            nothingMade.wasPutBackElsewhere = true
            return nothingMade
        }
        return nil
    }

    private func forget(_ id: String) {
        tries[id]?.cancel()
        tries[id] = nil
        var others: [ChangeLeftPartWay] = []
        for change in waiting where change.id != id {
            others.append(change)
        }
        waiting = others
    }

    /// A change of the whole course writes its settings too: every window
    /// takes them from the file, or the next save would write the old ones back.
    private func showTheSettingsAsTheyAreNow(_ change: ChangeLeftPartWay) {
        let settingsFile: URL = change.left.root
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(change.left.course, isDirectory: true)
            .appendingPathComponent("course_config.json")
        WorkspaceModel.followTheFile(at: settingsFile)
    }

    /// A preview the change stopped is started; one that is running is built
    /// again from the pages as they are now.
    private func showTheSectionAsItIsNow(_ change: ChangeLeftPartWay) async {
        guard let controller = controller(of: change) else {
            return
        }
        if controller.isPreviewRunning() {
            await controller.stopPreview()
            controller.startPreview()
        } else if change.previewWasStopped {
            controller.startPreview()
        }
    }

    private func startThePreviewOwed(_ change: inout ChangeLeftPartWay) {
        guard change.previewWasStopped else {
            return
        }
        change.previewWasStopped = false
        if let controller = controller(of: change), !controller.isPreviewRunning() {
            controller.startPreview()
        }
    }

    private func controller(of change: ChangeLeftPartWay) -> SectionWindowControllers.Controller? {
        guard let section = change.left.section else {
            return nil
        }
        return SectionWindowControllers.shared.controller(
            folderPath: change.left.root.path, courseCode: change.left.course, sectionNumber: section
        )
    }

    /// Between two tests.
    func forgetAll() {
        for (_, task) in tries {
            task.cancel()
        }
        tries = [:]
        waiting = []
        beingSettled = []
        keepsTryingEvery = .seconds(30)
    }
}

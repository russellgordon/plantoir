import Foundation
import Observation

/// What a teacher reads when only some of a change was made and Plantoir
/// could not put it back by itself (#1068; page four, drawings 25b, 25c and
/// 26b): what is done, what is not, the likely cause, and the ways out.
/// `shared-rules.json` → `undo.savesOfSeveralPages.whenPuttingBackFails`.
nonisolated struct ChangeLeftPartWay: Equatable, Sendable, Identifiable {

    // MARK: - Types

    /// The words, retyped from the contract and pinned key by key
    /// (`ChangeLeftPartWayTests`).
    enum Wording {

        // MARK: - Stored properties

        static let canPutBackOrFinish: String = "Plantoir can put everything back as it was, or finish the job."
        static let published: String = "Published"
        static let hidden: String = "Hidden"
        static let done: String = "Done"
        static let stillToDo: String = "Still to do"
        static let likelyCause: String = "Likely cause"
        static let driveOrAnotherProgram: String = "The drive was disconnected, or another program changed a page"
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

        static func onlyPartlyReady(course: String, section: String) -> String {
            return "\(course) Section \(section) is only partly ready for the start of the year."
        }
    }

    // MARK: - Stored properties

    let title: String

    /// What is done and what is not, then the likely cause.
    let rows: [FactsQuestionRow]

    /// The step itself, which Put Everything Back and Finish settle.
    let left: UndoLeftPartWay

    /// What was asked for.
    private let change: SaveThatStopped.Change

    /// The change stopped this section's preview first, and it is owed a
    /// start once the teacher has answered.
    var previewWasStopped: Bool = false

    /// Finish found every page put back already, by another window opening the
    /// working folder say: nothing was made, and nothing is left to finish.
    var wasPutBackElsewhere: Bool = false

    // MARK: - Computed properties

    var id: String {
        return left.key
    }

    /// What is true once `wasPutBackElsewhere`: the ordinary stop, whose Try
    /// Again makes the change from the start.
    var notMade: SaveThatStopped {
        return SaveThatStopped(title: change.title(noun: .class), row: nil)
    }

    /// What the alert says under the title, a paragraph each.
    var paragraphsUnderTheTitle: [String] {
        var paragraphs: [String] = [Wording.canPutBackOrFinish]
        for row in rows {
            paragraphs.append("\(row.label): \(row.value)")
        }
        return paragraphs
    }

    /// The same facts for an assistant. An outside one is not told that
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

    // MARK: - Initializer

    /// Nil for a change that has no such title in the contract (`saidFor`).
    init?(_ change: SaveThatStopped.Change, left: UndoLeftPartWay, standing: UndoLeftPartWay.Standing) {
        guard let title = ChangeLeftPartWay.title(of: change) else {
            return nil
        }
        self.title = title
        self.change = change
        self.left = left
        self.rows = ChangeLeftPartWay.rows(of: change, standing: standing)
    }

    // MARK: - Functions

    /// What to say for `error`, or nil when it is not a step left part way,
    /// or is one of a change with no words of its own here.
    @MainActor
    static func from(_ error: Error, change: SaveThatStopped.Change, course: Course, section: Int) -> ChangeLeftPartWay? {
        // The step this very error is about: an earlier one of the section may
        // still stand on its banner.
        guard case JournaledStepError.leftPartWay(_, _, let keptOriginals) = error,
              let left = UndoLeftPartWay.newest(
                  course: course.code, section: section, inWorkingFolderAt: course.workingFolderURL
              ), left.keptOriginals == keptOriginals else {
            return nil
        }
        return ChangeLeftPartWay(change, left: left, standing: left.standingAtTheStop)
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
        return ChangeLeftPartWay(change, left: left, standing: left.standingNow()) ?? self
    }

    static func title(of change: SaveThatStopped.Change) -> String? {
        switch change {
        case .published(let asked):
            return asked.isAWholeUnit ? Wording.onlySomePublished(asked.what) : nil
        case .hidden(let asked):
            return asked.isAWholeUnit ? Wording.onlySomeHidden(asked.what) : nil
        case .madeReady(let course, let section):
            return Wording.onlyPartlyReady(course: course, section: String(section))
        case .duplicated, .madeRoom, .reDated, .added:
            return nil
        }
    }

    static func rows(of change: SaveThatStopped.Change, standing: UndoLeftPartWay.Standing) -> [FactsQuestionRow] {
        let done: [String] = pageNames(standing.done)
        let stillToDo: [String] = pageNames(standing.stillToDo)
        var doneLabel: String = Wording.done
        var stillToDoLabel: String = Wording.stillToDo
        var areCounted: Bool = false
        switch change {
        case .published:
            doneLabel = Wording.published
            stillToDoLabel = Wording.hidden
        case .hidden:
            doneLabel = Wording.hidden
            stillToDoLabel = Wording.published
        case .madeReady, .duplicated, .madeRoom, .reDated, .added:
            areCounted = true
        }
        var rows: [FactsQuestionRow] = []
        if !done.isEmpty {
            rows.append(FactsQuestionRow(
                label: doneLabel, value: areCounted ? StartOfYearWording.pages(done.count) : list(of: done)
            ))
        }
        if !stillToDo.isEmpty {
            rows.append(FactsQuestionRow(
                label: stillToDoLabel,
                value: areCounted ? StartOfYearWording.pages(stillToDo.count) : list(of: stillToDo)
            ))
        }
        rows.append(FactsQuestionRow(label: Wording.likelyCause, value: Wording.driveOrAnotherProgram))
        return rows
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

    /// "Unit 3, Day 2 and Day 3": in the Finder's order, a unit named once
    /// for the pages of it that follow one another.
    static func list(of pages: [String]) -> String {
        let inOrder: [String] = pages.sorted { (first: String, second: String) -> Bool in
            return first.localizedStandardCompare(second) == .orderedAscending
        }
        var names: [String] = []
        var unitBefore: String? = nil
        for page in inOrder {
            var unit: String? = nil
            var name: String = page
            if let comma = page.range(of: ", ") {
                unit = String(page[..<comma.lowerBound])
                if unit == unitBefore {
                    name = String(page[comma.upperBound...])
                }
            }
            unitBefore = unit
            names.append(name)
        }
        guard names.count > 1, let last = names.popLast() else {
            return names.first ?? ""
        }
        return names.joined(separator: ", ") + " and " + last
    }
}

/// Every change this app left part way and has not yet put right (drawing
/// 25c): the banner of each section reads its own here, and until the teacher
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

    /// The change the banner of this section says, the last one left first.
    func change(folderPath: String, courseCode: String, sectionNumber: Int) -> ChangeLeftPartWay? {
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
                    let stillLeft: ChangeLeftPartWay? = await self.putEverythingBack(kept)
                    if stillLeft != nil {
                        self.tries[kept.id] = thisTry
                    }
                }
            }
        }
    }

    /// Nil when every page is as it was before the command; otherwise the
    /// change as it stands now, to be said again.
    func putEverythingBack(_ change: ChangeLeftPartWay) async -> ChangeLeftPartWay? {
        return await settle(change, .everythingBack)
    }

    /// Nil when the change is wholly made; otherwise as it stands now.
    func finish(_ change: ChangeLeftPartWay) async -> ChangeLeftPartWay? {
        return await settle(change, .everythingMade)
    }

    private func settle(_ change: ChangeLeftPartWay, _ wish: UndoSettleWish) async -> ChangeLeftPartWay? {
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
        let isSettled: Bool = await change.left.settleOffTheMainActor(wish)
        CourseActivity.endUndoMove(lease)
        beingSettled.remove(change.id)
        guard isSettled else {
            var now: ChangeLeftPartWay = change.asItStandsNow()
            now.previewWasStopped = change.previewWasStopped
            return now
        }
        change.left.forget()
        forget(change.id)
        await showTheSectionAsItIsNow(change)
        if wish == .everythingMade {
            let standing: UndoLeftPartWay.Standing = change.left.standingNow()
            if standing.done.isEmpty && !standing.stillToDo.isEmpty {
                var nothingMade: ChangeLeftPartWay = change
                nothingMade.wasPutBackElsewhere = true
                return nothingMade
            }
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

import SwiftUI

/// The plan of a re-date, of Make Room (#1151) and the last step of
/// Roll Over… as rows (#1118, #957), and what the sheet does when a change
/// could not be made (#958, #1068).
extension SectionVerbSheetModel {

    // MARK: - Computed properties

    var showsItsChangesAsRows: Bool {
        return reDateTable != nil || !otherChanges.isEmpty
    }

    /// Whether Try Again makes the change at once: the teacher was shown no
    /// plan, so there is none to work out again (a class added at once).
    var hasNoPlanToTryAgain: Bool {
        return planningCall == nil
    }

    /// Back is there on every step of Roll Over… but the first.
    var canGoBack: Bool {
        guard kind == .rollOver else {
            return false
        }
        switch stage {
        case .planned:
            return true
        case .choosing:
            return rollOver.domainShowing != nil
        default:
            return false
        }
    }

    // MARK: - Functions

    /// What the plan twin worked out.
    func show(planned outcome: AssistToolOutcome) {
        body = outcome.forTheCard
        planTable = outcome.planTable
        reDateTable = outcome.reDateTable
        otherChanges = outcome.otherChanges
        letGoOfTheStop()
        // A new plan opens with its already-right pages folded (#622).
        showsAlreadyRight = false
        stage = .planned
    }

    /// Whether `outcome` is the plan the teacher last read, so Try Again can
    /// carry it out without showing it again.
    func hasShown(_ outcome: AssistToolOutcome) -> Bool {
        return outcome.isPlan
            && outcome.forTheCard == body
            && outcome.planTable == planTable
            && outcome.reDateTable == reDateTable
            && outcome.otherChanges == otherChanges
    }

    /// Back: one step, every choice kept. From the last step it is the step
    /// shown before it, and the plan is let go, so Continue makes a new one.
    func goBack() {
        guard canGoBack else {
            return
        }
        if stage == .choosing {
            rollOver.goBack()
            return
        }
        pendingCall = nil
        planningCall = nil
        body = ""
        reDateTable = nil
        otherChanges = []
        stage = .choosing
    }

    /// What the write said. When it was stopped with nothing changed, the
    /// sheet goes back to what the teacher last read, the plan or the choice,
    /// and the alert over it says so (ruling 219.1); the plan is also what
    /// Try Again compares the next one with (`hasShown`).
    func show(finished outcome: AssistToolOutcome) {
        letGoOfTheStop()
        if let away = outcome.folderAway {
            stoppedChange = StoppedChange.theFolderIsAway(away)
            stage = stageLastRead
            return
        }
        if kind == .rollOver, let stop = outcome.rollOverStoppedAt {
            rollOverStoppedAt = stop
            stoppedChange = StoppedChange(rollOver: stop, course: courseName, section: sectionNumber, noun: noun)
            stage = stageLastRead
            return
        }
        if let stopped = outcome.saveStopped {
            saveStopped = stopped
            wasStoppedForAnotherChange = stopped.isForAnotherChange
            stoppedChange = StoppedChange(stopped)
            stage = stageLastRead
            return
        }
        if let stopped = outcome.backupStopped {
            stoppedChange = StoppedChange(stopped)
            stage = stageLastRead
            return
        }
        if let left = outcome.leftPartWay {
            showThatItIsLeftPartWay(left)
            return
        }
        body = outcome.summary
        stage = .finished
        // The change was made: its answer is behind the alert (#1175). With
        // both to say, the front page is first.
        anotherProgramToSayNext = outcome.anotherProgramChanged
        if let behind = outcome.frontPageStillShows {
            if !sheetHasGone {
                behind.noteThatItIsSaid()
            }
            stoppedChange = StoppedChange(behind)
        } else {
            sayWhatAnotherProgramChanged()
        }
    }

    /// The page another program saved in the same change, when there is one:
    /// at once, or when the front page's message is over. Not with the sheet
    /// gone, when nobody is there to read it.
    private func sayWhatAnotherProgramChanged() {
        guard let another = anotherProgramToSayNext else {
            return
        }
        anotherProgramToSayNext = nil
        if !sheetHasGone {
            stoppedChange = StoppedChange(another)
        }
    }

    /// Try Again on the front page alone: the wheel, then the change's own
    /// answer again, with the alert over it while the front page is behind.
    /// Where the front page was all there was to change, what it shows now is
    /// the answer, in place of "already published" (ruling 227.3).
    func tryTheFrontPageAgain(
        _ behind: FrontPageStillShows, _ again: () async -> FrontPageStillShows.TriedAgain
    ) async {
        letGoOfTheStop()
        stage = .working
        let tried: FrontPageStillShows.TriedAgain = await again()
        if behind.isAllThatWasLeft, case .nowShows(let className) = tried {
            body = FrontPageStillShows.Wording.nowShows(class: className)
        }
        stage = .finished
        if let stillBehind = tried.stillBehind {
            if !sheetHasGone {
                stillBehind.noteThatItIsSaid()
            }
            stoppedChange = StoppedChange(stillBehind)
        } else {
            sayWhatAnotherProgramChanged()
        }
    }

    /// Done, where the sheet stays with its answer to read. A front page left
    /// behind is remembered for the next preview or deploy (ruling 227.5), and
    /// another program's change of the page is said after it.
    func leaveTheStop(_ verbs: SectionVerbs?) {
        if let behind = stoppedChange?.frontPage {
            FrontPageLeftBehind.leave(behind, in: course, windowsVerbs: verbs)
        }
        letGoOfTheStop()
        sayWhatAnotherProgramChanged()
    }

    /// Put Everything Back or Finish: the wheel while it works. True once it
    /// has worked; otherwise what there is to say is said: the same again, as
    /// it stands now, or another program's version kept.
    func settle(_ left: ChangeLeftPartWay, _ wish: UndoSettleWish) async -> Bool {
        letGoOfTheStop()
        waitsForAnAnswer = false
        stage = .working
        let stillLeft: ChangeLeftPartWay?
        if wish == .everythingMade {
            stillLeft = await ChangesLeftPartWay.shared.finish(
                left, thePreviewFollows: kind != .laterClassesAtDeploy
            )
        } else {
            stillLeft = await ChangesLeftPartWay.shared.putEverythingBack(left)
        }
        let isDone: Bool = stillLeft == nil || stillLeft?.anotherProgramsVersion != nil
        if wish == .everythingMade && isDone {
            noteThatFinishWorked(left)
        }
        guard let stillLeft else {
            return true
        }
        if let kept = stillLeft.anotherProgramsVersion, kept.isSaidInATable {
            stage = .versionsKept(kept)
            return false
        }
        // First: a button that worked with another program's version kept
        // still has its page rows, and nothing of it is left part way.
        let hasWorked: Bool = stillLeft.anotherProgramsVersion != nil
        if !hasWorked && !stillLeft.wasPutBackElsewhere {
            showThatItIsLeftPartWay(stillLeft)
            return false
        }
        stoppedChange = StoppedChange(stillLeft)
        if stillLeft.wasPutBackElsewhere {
            saveStopped = stillLeft.notMade
            wasStoppedForAnotherChange = false
        }
        stage = stageLastRead
        return false
    }

    /// Nothing is stopped: a change is tried again, or something else is
    /// shown.
    func letGoOfTheStop() {
        rollOverStoppedAt = nil
        saveStopped = nil
        stoppedChange = nil
    }
}

extension SectionVerbSheet {

    // MARK: - Stored properties

    /// How many rows the last step of Roll Over… shows before its table
    /// scrolls: fewer than a re-date's own sheet, since rows for the other
    /// changes are under it (`RollOverLastStepTests` measures the tallest
    /// against `CopyPageChecklist.tallestSheet`).
    static let mostRowsShownAboveOtherChanges: Int = 6

    // MARK: - Computed properties

    @ViewBuilder
    var changesAsRows: some View {
        if let table = model.reDateTable {
            // By position: the count may be the only sentence.
            ForEach(0..<table.sentences.count, id: \.self) { (position: Int) in
                Text(table.sentences[position])
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("sectionVerbSheetReDateSentence")
            }
            reDateRowsTable(table)
                .layoutPriority(1)
            if !table.note.isEmpty {
                Text(table.note)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("sectionVerbSheetReDateNote")
            }
        } else {
            Text(model.body)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("sectionVerbSheetBody")
        }
        if !model.otherChanges.isEmpty {
            FactsQuestionFacts(rows: model.otherChanges, identifier: "sectionVerbSheetOtherChanges")
        }
    }

    /// Page, Date now, New date and Why (What changes, for Make Room): read, not chosen, so no selection.
    func reDateRowsTable(_ table: ReDateTable) -> some View {
        let widths: ReDateTable.LastColumn.Widths = table.lastColumn.widths
        return Table(sorted(table.rows), sortOrder: $reDateSortOrder) {
            TableColumn(AssistWording.menuPlanPageColumn, value: \.title) { (row: ReDateTable.Row) in
                Text(row.title)
                    .help(row.title)
            }
            .width(min: widths.page.least, ideal: widths.page.opening)
            TableColumn(AssistWording.menuDateNowColumn, value: \.dateNow) { (row: ReDateTable.Row) in
                Text(row.dateNow)
                    .monospacedDigit()
            }
            .width(min: 80, ideal: widths.date, max: 120)
            TableColumn(AssistWording.menuNewDateColumn, value: \.newDate) { (row: ReDateTable.Row) in
                Text(row.newDate)
                    .monospacedDigit()
            }
            .width(min: 80, ideal: widths.date, max: 120)
            TableColumn(table.lastColumn.heading, value: \.why) { (row: ReDateTable.Row) in
                Text(row.why)
                    .help(row.why)
            }
            .width(min: widths.last.least, ideal: widths.last.opening)
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .flexibleTableHeight(reDateTableHeight(table))
        .accessibilityLabel(Text(AccessibilityNames.planTable))
        .accessibilityIdentifier("sectionVerbSheetReDateTable")
    }

    // MARK: - Functions

    /// The rows in the order a heading was clicked for; rows alike in that
    /// column stay in the table's own order.
    func sorted(_ rows: [ReDateTable.Row]) -> [ReDateTable.Row] {
        var order: [KeyPathComparator<ReDateTable.Row>] = reDateSortOrder
        order.append(KeyPathComparator(\.position))
        return rows.sorted(using: order)
    }

    func reDateTableHeight(_ table: ReDateTable) -> CGFloat {
        let most: Int = model.otherChanges.isEmpty
            ? SectionVerbSheet.mostPlanRowsShown
            : SectionVerbSheet.mostRowsShownAboveOtherChanges
        return ListTableMetrics.height(forRowCount: min(table.rows.count, most), showsHeader: true)
    }
}

extension ReDateTable.LastColumn {

    // MARK: - Types

    /// The columns' widths: the least a column can be made, and what it opens
    /// at when the sheet has the room.
    struct Widths {

        // MARK: - Stored properties

        let page: (least: CGFloat, opening: CGFloat)
        let date: CGFloat
        let last: (least: CGFloat, opening: CGFloat)
    }

    // MARK: - Computed properties

    /// What changes is never narrower than "new, and hidden until you
    /// publish it", which every Make Room plan has (#1151).
    var widths: Widths {
        switch self {
        case .why:
            return Widths(page: (least: 90, opening: 140), date: 90, last: (least: 120, opening: 180))
        case .whatChanges:
            return Widths(page: (least: 100, opening: 120), date: 82, last: (least: 234, opening: 240))
        }
    }
}

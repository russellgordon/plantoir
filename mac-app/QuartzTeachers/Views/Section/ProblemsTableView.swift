import SwiftUI

/// One row of the Problems table, as the table sorts and shows it.
nonisolated struct ProblemsTableRow: Identifiable, Hashable, Sendable {

    // MARK: - Stored properties

    let row: SectionProblemRow
    let state: SectionProblemsRules.RowState
    let kindLabel: String
    let page: String
    let firstFound: Date

    // MARK: - Computed properties

    var id: String {
        return row.id
    }

    /// What the Problem column says.
    var problem: String {
        if state == .fixedInTheSource {
            return SectionProblemsWording.fixedInTheSource
        }
        if !row.name.isEmpty {
            return row.name
        }
        // Written by an earlier Plantoir, until the next preview or deploy.
        return row.item.isEmpty ? row.sentence : row.item
    }
}

/// A section's Problems tab (#717): one row per problem its last build met,
/// with a tick per row — ticked means included in what Fix with Claude… and
/// Fix with Codex… hand over — sortable by kind, and the repair inline where
/// a problem has one, because the alert no longer comes with every build.
///
/// The Fix buttons sit under the table (#717 part two, `FixWithAssistant`):
/// one per outside assistant, never on a course kept for reference, enabled
/// while its assistant is installed (`OutsideAssistantPresence`, never asked
/// while this view draws) and a ticked row is still this section's problem.
/// Since #990 one whose assistant is missing is dimmed, not left out, and a
/// dimmed button's help tag and VoiceOver hint say why.
///
/// The list names each problem in a few words, and the chosen one is explained
/// under it (#1235, ruling 306), as Mail shows the chosen message below its
/// list. HIG, Lists and tables: "list item titles only, letting people choose
/// an item to reveal its content in a detail view." One row is always chosen,
/// so the explanation is never empty.
///
/// Drawn OVER the section's site, which stays mounted underneath (see
/// `DetailTabs`).
struct ProblemsTableView: View {

    // MARK: - Types

    /// The least each pane is drawn at.
    struct PaneHeights: Equatable {

        // MARK: - Stored properties

        let list: CGFloat
        let explanation: CGFloat
    }

    /// The least the columns that share the list's room are drawn at.
    struct ColumnWidths: Equatable {

        // MARK: - Stored properties

        let kindAndPage: CGFloat
        let problem: CGFloat
    }

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int
    let folder: URL
    let record: SectionProblemsRecord
    let others: [SectionProblemsRecord]

    /// Puts a fixable problem right, as the alert's button does.
    let repair: (SiteHealthFinding) -> Void

    @State var sortOrder: [KeyPathComparator<ProblemsTableRow>] = [
        KeyPathComparator(\ProblemsTableRow.kindLabel),
    ]

    /// The row explained under the list.
    @State var chosenID: String?

    /// This tab's own name, for what Edit ▸ Copy copies.
    @State var tabID: UUID = UUID()

    @Environment(WorkspaceModel.self) var workspace

    /// Why a Fix button's door did not open, for its alert.
    @State var doorProblem: String?

    /// Which door's alert `doorProblem` is.
    @State var doorThatFailed: FixWithAssistant.Assistant = .claude

    /// A Claude, Codex or GitHub Copilot session already open on the course, or the course
    /// busy: the refusal Revise With ▸ makes at the click (#458).
    @State var reviseRefusal: WorkspaceModel.ReviseRefusal?

    // MARK: - Computed properties

    var store: SectionProblems {
        return SectionProblems.shared
    }

    var presence: OutsideAssistantPresence {
        return OutsideAssistantPresence.shared
    }

    /// What a Fix button would hand over now.
    var handover: FixWithAssistant.Handover {
        return FixWithAssistant.handover(record: record, others: others, isTicked: { (rowID: String) -> Bool in
            return store.isTicked(rowID, folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        })
    }

    /// The three Fix with buttons are drawn on every course not kept for
    /// reference, whatever this Mac has (#990, D11).
    var showsFixButtons: Bool {
        return FixWithAssistant.buttonIsShown(courseIsKeptForReference: course.isKeptForReference)
    }

    /// Every row, in the order the teacher sorted them.
    var tableRows: [ProblemsTableRow] {
        var made: [ProblemsTableRow] = []
        for row in record.rows {
            made.append(ProblemsTableRow(
                row: row,
                state: SectionProblemsRules.state(of: row, in: record, others: others),
                kindLabel: SectionProblemsWording.label(ofKind: row.kind),
                page: SectionProblemsWording.pageColumn(for: row, section: sectionNumber),
                firstFound: row.firstSeen ?? .distantPast
            ))
        }
        return made.sorted(using: sortOrder)
    }

    /// Whether any row has a repair button in its Problem column.
    var aRowHasARepair: Bool {
        for tableRow in tableRows where repairTitle(for: tableRow) != nil {
            return true
        }
        return false
    }

    /// The rows' ids, in the order the list shows them.
    var listedIDs: [String] {
        var ids: [String] = []
        for tableRow in tableRows {
            ids.append(tableRow.id)
        }
        return ids
    }

    /// The explanation of the chosen row, or nil when the list is empty.
    var explanation: ProblemExplanation? {
        let chosen: String? = ProblemsTableView.rowToChoose(wanted: chosenID, before: nil, listed: listedIDs)
        for tableRow in tableRows where tableRow.id == chosen {
            return ProblemExplanation(
                of: tableRow.row, page: tableRow.page, lastSeen: ProblemsTableView.dateText(tableRow.row.lastSeen ?? .distantPast)
            )
        }
        return nil
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(SectionProblemsWording.intro(course: course.displayCode, section: String(sectionNumber)))
                .foregroundStyle(.secondary)
                .padding(.horizontal)
                .padding(.top, 10)
            // HIG, Split views: "A split view includes dividers between
            // panes that can support dragging to resize them", and "Set
            // reasonable defaults for minimum and maximum pane sizes."
            // The two panes share the height there is, so they never ask for
            // more than the tab has and push the tab bar out of sight.
            GeometryReader { room in
                let least: PaneHeights = ProblemsTableView.leastHeights(in: room.size.height)
                VSplitView {
                    list
                        .frame(maxWidth: .infinity, minHeight: least.list, maxHeight: .infinity)
                        .layoutPriority(1)
                    // The list has the height to spare; the explanation opens at
                    // its least, which holds an ordinary problem whole.
                    explanationPane
                        .frame(maxWidth: .infinity, minHeight: least.explanation, maxHeight: .infinity)
                }
            }
            .background(KeepsTheKeyLoopWhole())
            if showsFixButtons {
                fixButtons
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background(.background)
        .onChange(of: listedIDs, initial: true) { _, listed in
            chosenID = ProblemsTableView.rowToChoose(wanted: chosenID, before: nil, listed: listed)
        }
        .onChange(of: chosenID) { before, wanted in
            // A click below the last row chooses nothing: the row stays.
            chosenID = ProblemsTableView.rowToChoose(wanted: wanted, before: before, listed: listedIDs)
        }
        .onChange(of: explanation?.copied, initial: true) { _, copied in
            workspace.chosenProblem = nil
            if let copied {
                workspace.chosenProblem = ChosenProblem(tab: tabID, text: copied)
            }
        }
        .onDisappear {
            if workspace.chosenProblem?.tab == tabID {
                workspace.chosenProblem = nil
            }
        }
        .alert(
            doorThatFailed.didNotOpenTitle,
            isPresented: Binding(
                get: { doorProblem != nil },
                set: { showing in
                    if !showing {
                        doorProblem = nil
                    }
                }
            )
        ) {
            Button("OK") {
                doorProblem = nil
            }
        } message: {
            Text(doorProblem ?? "")
        }
        .alertLook(.fixWithDidNotOpen)
        .alert(
            reviseRefusal?.title ?? "",
            isPresented: Binding(
                get: { reviseRefusal != nil },
                set: { showing in
                    if !showing {
                        reviseRefusal = nil
                    }
                }
            )
        ) {
            Button("OK") {
                reviseRefusal = nil
            }
        } message: {
            Text(reviseRefusal?.message ?? "")
        }
        .alertLook(.fixWithCannotStart)
    }

    /// The problems, one in a row. The columns open at their least, which fits
    /// the smallest window, and share out the room a wider one has. HIG, Lists and
    /// tables: "When a table is narrow [...] you want content to remain
    /// recognizable and easy to read."
    var list: some View {
        let least: ColumnWidths = ProblemsTableView.leastWidths(aRowHasARepair: aRowHasARepair)
        return Table(tableRows, selection: $chosenID, sortOrder: $sortOrder) {
            TableColumn(SectionProblemsWording.columnIncluded) { tableRow in
                Toggle(SectionProblemsWording.columnIncluded, isOn: tickBinding(for: tableRow.id))
                    .labelsHidden()
                    .accessibilityIdentifier("problemTick-\(tableRow.id)")
            }
            .width(54)
            TableColumn(SectionProblemsWording.columnKind, value: \ProblemsTableRow.kindLabel)
                .width(min: least.kindAndPage, ideal: least.kindAndPage, max: 150)
            TableColumn(SectionProblemsWording.columnPage, value: \ProblemsTableRow.page)
                .width(min: least.kindAndPage, ideal: least.kindAndPage)
            TableColumn(SectionProblemsWording.columnProblem) { tableRow in
                problemCell(tableRow)
            }
            .width(min: least.problem, ideal: least.problem)
            TableColumn(SectionProblemsWording.columnFirstFound, value: \ProblemsTableRow.firstFound) { tableRow in
                Text(ProblemsTableView.dateText(tableRow.firstFound))
            }
            // Wide enough for the longest date, which says nothing when cut.
            .width(ProblemsTableView.dateColumnWidth)
        }
        .accessibilityIdentifier("problemsTable")
    }

    /// The chosen problem, explained; empty only while the list is.
    @ViewBuilder
    var explanationPane: some View {
        if let explanation {
            ProblemExplanationPane(explanation: explanation)
                // Another problem is shown from its top.
                .id(chosenID)
        } else {
            Color.clear
        }
    }

    /// Fix with Claude…, Fix with Codex… and Fix with GitHub Copilot…,
    /// trailing under the table, in that order. Each is dimmed while its
    /// assistant is not on this Mac (#990, D11, Russell's ruling Q9) or
    /// while no row is handed over.
    var fixButtons: some View {
        let hasRows: Bool = handover.hasRows
        return HStack(spacing: 8) {
            Spacer()
            fixButton(.claude, identifier: "fixWithClaude", installed: presence.claudeIsInstalled, hasRows: hasRows)
            fixButton(.codex, identifier: "fixWithCodex", installed: presence.codexIsInstalled, hasRows: hasRows)
            fixButton(.copilot, identifier: "fixWithCopilot", installed: presence.copilotIsInstalled, hasRows: hasRows)
        }
        .padding(.horizontal)
        .padding(.bottom, 10)
    }

    // MARK: - Functions

    /// The list at 130 points and the explanation at 180, or less of each
    /// where the tab has not that much height.
    static func leastHeights(in height: CGFloat) -> PaneHeights {
        let list: CGFloat = max(0, min(130, height / 2))
        let explanation: CGFloat = max(0, min(180, height - list - 1))
        return PaneHeights(list: list, explanation: explanation)
    }

    /// A repair button is whole in the smallest window: the Problem column
    /// then opens at its width (155 points) and Kind and Page give up a little.
    static func leastWidths(aRowHasARepair: Bool) -> ColumnWidths {
        if aRowHasARepair {
            return ColumnWidths(kindAndPage: 62, problem: 158)
        }
        return ColumnWidths(kindAndPage: 70, problem: 110)
    }

    /// As wide as the longest date of a year in the teacher's own format.
    static let dateColumnWidth: CGFloat = {
        let font: NSFont = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        var widest: CGFloat = 0
        for month in 1...12 {
            for hour in [10, 22] {
                let parts: DateComponents = DateComponents(year: 2026, month: month, day: 28, hour: hour, minute: 48)
                guard let date = Calendar.current.date(from: parts) else {
                    continue
                }
                widest = max(widest, (dateText(date) as NSString).size(withAttributes: [.font: font]).width)
            }
        }
        // A cell keeps a few points clear at each side of its words.
        return widest.rounded(.up) + 8
    }()

    /// Which row is chosen: the one wanted, else the one chosen before, else
    /// the first, so that one always is while the list has any.
    static func rowToChoose(wanted: String?, before: String?, listed: [String]) -> String? {
        if let wanted, listed.contains(wanted) {
            return wanted
        }
        if let before, listed.contains(before) {
            return before
        }
        return listed.first
    }

    /// One Fix with button: enabled only while its assistant is installed
    /// and a row is handed over, with the hint that says which is missing.
    func fixButton(
        _ assistant: FixWithAssistant.Assistant, identifier: String, installed: Bool, hasRows: Bool
    ) -> some View {
        return Button(assistant.buttonTitle) {
            fix(with: assistant)
        }
        .disabled(!FixWithAssistant.buttonIsEnabled(assistantIsInstalled: installed, hasRows: hasRows) || workspace.folderIsAway)
        // The same reason as a help tag (#990 review), so a sighted teacher
        // who holds the pointer over a dimmed button reads why: HIG,
        // Offering help, "Consider offering context-sensitive tooltips".
        // Empty, so no tag, while a press would work.
        .help(FixWithAssistant.buttonHint(assistantIsInstalled: installed, hasRows: hasRows))
        .accessibilityIdentifier(identifier)
        .accessibilityHint(Text(FixWithAssistant.buttonHint(assistantIsInstalled: installed, hasRows: hasRows)))
    }

    /// The problem in a few words, with its repair beside it where there is
    /// room for both, or under it in a narrow column, so neither is cut.
    @ViewBuilder
    func problemCell(_ tableRow: ProblemsTableRow) -> some View {
        if let title = repairTitle(for: tableRow) {
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) {
                    Text(tableRow.problem)
                    repairButton(title, for: tableRow)
                }
                .fixedSize()
                VStack(alignment: .leading, spacing: 4) {
                    Text(tableRow.problem)
                        .lineLimit(3)
                    repairButton(title, for: tableRow)
                }
            }
        } else if tableRow.state == .fixedInTheSource {
            Text(tableRow.problem)
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("problemFixedInTheSource-\(tableRow.id)")
        } else {
            Text(tableRow.problem)
                .lineLimit(3)
        }
    }

    /// The repair button's words, or nil for a row with no repair.
    func repairTitle(for tableRow: ProblemsTableRow) -> String? {
        if tableRow.state != .current || !tableRow.row.fixable || course.isKeptForReference {
            return nil
        }
        return SiteHealthRepair.buttonTitle(for: [finding(for: tableRow.row)])
    }

    /// Puts a problem right. In a table a button's plain style is words with
    /// no shape (#1255); HIG, Buttons: "The standard button type in macOS is
    /// known as a push button."
    func repairButton(_ title: String, for tableRow: ProblemsTableRow) -> some View {
        Button(title) {
            workspace.whenTheFolderIsThere {
                repair(finding(for: tableRow.row))
            }
        }
        .buttonStyle(.bordered)
        .controlSize(.small)
        .disabled(workspace.folderIsAway)
        .accessibilityIdentifier("problemRepair-\(tableRow.id)")
    }

    /// The folder problem a row is, for the repair: the same name, words and
    /// course the build's own finding has.
    func finding(for row: SectionProblemRow) -> SiteHealthFinding {
        return SiteHealthFinding(
            name: row.kind, sentence: row.sentence, detail: row.detail,
            fixable: row.fixable, course: course.code, section: sectionNumber
        )
    }

    /// Opens `assistant`'s door with the ticked problems in its opening
    /// message, after the refusal Revise With ▸ makes at the click; and, once
    /// it has opened, says so on the trail.
    func fix(with assistant: FixWithAssistant.Assistant) {
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: { fix(with: assistant) }) {
            return
        }
        let item: CourseActivity.ReviseItem = CourseActivity.reviseItem(for: assistant)
        if let refusal = workspace.reviseRefusal(item: item, courseCode: course.code, sectionNumber: nil) {
            reviseRefusal = refusal
            return
        }
        let handedOver: FixWithAssistant.Handover = handover
        guard let greeting = FixWithAssistant.greeting(
            rows: handedOver.rows,
            courseCode: course.code,
            courseName: course.configuration.shownCourseName,
            sectionNumber: sectionNumber,
            occasion: record.occasion
        ) else {
            return
        }
        let opened: Bool
        switch assistant {
        case .claude:
            opened = ClaudeCodeLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: greeting.text
            )
        case .codex:
            opened = CodexLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: greeting.text
            )
        case .copilot:
            opened = CopilotLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: greeting.text
            )
        }
        if opened {
            FixWithAssistant.noteOnTheTrail(
                assistant: assistant,
                handover: handedOver,
                greeting: greeting,
                courseCode: course.code,
                sectionNumber: sectionNumber
            )
            return
        }
        doorThatFailed = assistant
        doorProblem = CourseActivity.couldNotStartSentence(for: assistant, courseCode: course.code)
    }

    func tickBinding(for rowID: String) -> Binding<Bool> {
        return Binding(
            get: {
                return store.isTicked(rowID, folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
            },
            set: { ticked in
                store.setTicked(ticked, rowID: rowID, folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
            }
        )
    }

    static func dateText(_ date: Date) -> String {
        if date == .distantPast {
            return ""
        }
        return date.formatted(date: .abbreviated, time: .shortened)
    }
}

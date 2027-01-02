import SwiftUI

/// One row of the Problems table, as the table sorts and shows it.
nonisolated struct ProblemsTableRow: Identifiable, Hashable, Sendable {

    // MARK: - Stored properties

    let row: SectionProblemRow
    let state: SectionProblemsRules.RowState
    let kindLabel: String
    let page: String
    let firstFound: Date

    /// Whether another row has the same kind on the same page.
    let sharesItsKindAndPage: Bool

    /// Whether another row's box would still be called the same.
    var sharesItsTickName: Bool = false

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

    /// What VoiceOver calls the row's tick box (#778, #1217), as Windows
    /// names its own (`NameOfTheRow`): the kind and page, and when another row
    /// has both the same, the whole place and what is wrong. Rows still alike,
    /// such as two files too large for Cloudflare Pages, which are on no page,
    /// are followed by what went wrong, which names the file (#1271).
    var tickName: String {
        if sharesItsTickName {
            let whatWentWrong: String = ProblemExplanation(of: row, page: page, lastSeen: "").whatWentWrong
            return "\(tickNameByPlace), \(whatWentWrong)"
        }
        return tickNameByPlace
    }

    /// The box's name before rows that are still alike are told apart.
    var tickNameByPlace: String {
        if sharesItsKindAndPage {
            let place: String = ProblemExplanation(of: row, page: page, lastSeen: "").place
            return "\(SectionProblemsWording.columnIncluded): \(kindLabel), \(place), \(problem)"
        }
        return "\(SectionProblemsWording.columnIncluded): \(kindLabel), \(page)"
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

    /// What Kind, Page and the problem's own column open at.
    struct ColumnWidths: Equatable {

        // MARK: - Stored properties

        let kindLeast: CGFloat
        let kind: CGFloat
        let pageLeast: CGFloat
        let page: CGFloat
        let problemLeast: CGFloat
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
    @State var keyboard: ListKeyboard = ListKeyboard()

    /// Why a Fix button's door did not open, for its alert.
    @State var doorProblem: String?

    /// Which door's alert `doorProblem` is.
    @State var doorThatFailed: FixWithAssistant.Assistant = .claude

    /// A Claude, Codex or GitHub Copilot session already open on the course, or the course
    /// busy: the refusal Revise With ▸ makes at the click (#458).
    @State var reviseRefusal: WorkspaceModel.ReviseRefusal?

    /// As wide as the longest date of a year in the teacher's own format.
    static let dateColumnWidth: CGFloat = {
        var dates: [String] = []
        for month in 1...12 {
            for hour in [10, 22] {
                let parts: DateComponents = DateComponents(year: 2026, month: month, day: 28, hour: hour, minute: 48)
                guard let date = Calendar.current.date(from: parts) else {
                    continue
                }
                dates.append(dateText(date))
            }
        }
        return widthHolding(dates)
    }()

    /// The Include column, and the least the problem's own column is drawn at.
    static let includedColumnWidth: CGFloat = 54
    static let problemColumnLeast: CGFloat = 90
    static let pageColumnLeast: CGFloat = 70

    /// What the table keeps clear between and beside its five columns.
    static let clearOfTheColumns: CGFloat = 5 * 17 + 15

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
        // Counted by the kind's words: several kinds are called the same.
        var rowsOfAKindOnAPage: [[String]: Int] = [:]
        for row in record.rows {
            let page: String = SectionProblemsWording.pageColumn(for: row, section: sectionNumber)
            rowsOfAKindOnAPage[[SectionProblemsWording.label(ofKind: row.kind), page], default: 0] += 1
        }
        var made: [ProblemsTableRow] = []
        for row in record.rows {
            let page: String = SectionProblemsWording.pageColumn(for: row, section: sectionNumber)
            let kindLabel: String = SectionProblemsWording.label(ofKind: row.kind)
            made.append(ProblemsTableRow(
                row: row,
                state: SectionProblemsRules.state(of: row, in: record, others: others),
                kindLabel: kindLabel,
                page: page,
                firstFound: row.firstSeen ?? .distantPast,
                sharesItsKindAndPage: rowsOfAKindOnAPage[[kindLabel, page], default: 0] > 1
            ))
        }
        var rowsOfAName: [String: Int] = [:]
        for tableRow in made {
            rowsOfAName[tableRow.tickNameByPlace, default: 0] += 1
        }
        for index in made.indices {
            made[index].sharesItsTickName = rowsOfAName[made[index].tickNameByPlace, default: 0] > 1
        }
        return made.sorted(using: sortOrder)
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
                    list(in: room.size.width)
                        .frame(maxWidth: .infinity, minHeight: least.list, maxHeight: .infinity)
                        .layoutPriority(1)
                    // The list has the height to spare; the explanation opens at
                    // its least, which holds an ordinary problem whole.
                    explanationPane
                        .frame(maxWidth: .infinity, minHeight: least.explanation, maxHeight: .infinity)
                }
            }
            .background(KeepsTheKeyLoopWhole(rows: listedIDs, keyboard: keyboard))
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

    /// The problems, one in a row. The columns fit the smallest window, and the
    /// problem's own has the room a wider one leaves. A kind or
    /// a page is never cut: its column is as wide as its words where there is
    /// room, and they go on to another line where there is not. HIG, Lists and
    /// tables: "When a table is narrow [...] you want content to remain
    /// recognizable and easy to read."
    func list(in width: CGFloat) -> some View {
        let widths: ColumnWidths = ProblemsTableView.columnWidths(in: width, rows: tableRows)
        return Table(tableRows, selection: $chosenID, sortOrder: $sortOrder) {
            TableColumn(SectionProblemsWording.columnIncluded) { tableRow in
                Toggle(SectionProblemsWording.columnIncluded, isOn: tickBinding(for: tableRow.id))
                    .labelsHidden()
                    // HIG, VoiceOver: "System-provided controls have generic
                    // labels by default, but you should provide more
                    // descriptive labels that convey your app’s functionality."
                    .accessibilityLabel(Text(tableRow.tickName))
                    .accessibilityIdentifier("problemTick-\(tableRow.id)")
            }
            .width(ProblemsTableView.includedColumnWidth)
            TableColumn(SectionProblemsWording.columnKind, value: \ProblemsTableRow.kindLabel) { tableRow in
                Text(tableRow.kindLabel)
                    .lineLimit(nil)
            }
            .width(min: widths.kindLeast, ideal: widths.kind, max: 150)
            TableColumn(SectionProblemsWording.columnPage, value: \ProblemsTableRow.page) { tableRow in
                Text(tableRow.page)
                    .lineLimit(nil)
            }
            .width(min: widths.pageLeast, ideal: widths.page)
            TableColumn(SectionProblemsWording.columnProblem) { tableRow in
                problemCell(tableRow)
            }
            .width(min: widths.problemLeast, ideal: widths.problem)
            TableColumn(SectionProblemsWording.columnFirstFound, value: \ProblemsTableRow.firstFound) { tableRow in
                Text(ProblemsTableView.dateText(tableRow.firstFound))
            }
            // Wide enough for the longest date, which says nothing when cut.
            .width(ProblemsTableView.dateColumnWidth)
        }
        // Space ticks the chosen row, as in Publish Pages… (ruling 365.4),
        // but on a row's repair button it presses the button.
        .spaceTicksTheChosenRow(keyboard) {
            guard let chosenID else {
                return false
            }
            tickBinding(for: chosenID).wrappedValue.toggle()
            return true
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

    /// The room the boxes and the dates leave, shared out. Kind is never
    /// narrower than its longest single word. The problem's own column comes
    /// first, to 160 points, then Kind to the width of its words; then Page
    /// has two fifths of the rest at most, so that a long page goes on to
    /// another line and the problem keeps room for its repair button. Page is
    /// not narrower than its longest single word either, while the problem
    /// keeps its 160. A window made narrower takes any column towards its
    /// least, so the problem's own least is 160 too, or all the room there is.
    static func columnWidths(in width: CGFloat, rows: [ProblemsTableRow]) -> ColumnWidths {
        var kinds: [String] = []
        var kindWords: [String] = []
        var pages: [String] = []
        var pageWords: [String] = []
        for row in rows {
            kinds.append(row.kindLabel)
            pages.append(row.page)
            for word in row.kindLabel.split(separator: " ") {
                kindWords.append(String(word))
            }
            // A line may end after the / of a path, as it may at a space.
            for folder in row.page.split(separator: "/") {
                for word in folder.split(separator: " ") {
                    pageWords.append("\(word)/")
                }
            }
        }
        let room: CGFloat = width - includedColumnWidth - dateColumnWidth - clearOfTheColumns
        let kindLeast: CGFloat = widthHolding(kindWords)
        let pageLeast: CGFloat = max(pageColumnLeast, min(widthHolding(pageWords), room - kindLeast - 160))
        let kind: CGFloat = max(kindLeast, min(widthHolding(kinds), room - pageLeast - 160))
        let rest: CGFloat = room - kind
        let page: CGFloat = max(pageLeast, min(widthHolding(pages), rest - 160, rest * 0.4))
        let problemLeast: CGFloat = max(problemColumnLeast, min(160, room - kindLeast - pageLeast))
        let problem: CGFloat = max(problemLeast, rest - page)
        return ColumnWidths(
            kindLeast: kindLeast, kind: kind, pageLeast: pageLeast, page: page, problemLeast: problemLeast, problem: problem
        )
    }

    /// A column this wide cuts none of `words`, each on one line.
    static func widthHolding(_ words: [String]) -> CGFloat {
        let font: NSFont = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        var widest: CGFloat = 0
        for said in words {
            widest = max(widest, (said as NSString).size(withAttributes: [.font: font]).width)
        }
        // A few points to spare, so that no word stands at the very edge.
        return widest.rounded(.up) + 8
    }

    /// The list at 130 points and the explanation at 180, or less of each
    /// where the tab has not that much height.
    static func leastHeights(in height: CGFloat) -> PaneHeights {
        let list: CGFloat = max(0, min(130, height / 2))
        let explanation: CGFloat = max(0, min(180, height - list - 1))
        return PaneHeights(list: list, explanation: explanation)
    }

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

    /// The problem's words, whole, and its repair button: beside the words
    /// where both fit on one line, else under them.
    @ViewBuilder
    func problemCell(_ tableRow: ProblemsTableRow) -> some View {
        if tableRow.state == .fixedInTheSource {
            Text(tableRow.problem)
                .lineLimit(nil)
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("problemFixedInTheSource-\(tableRow.id)")
        } else if tableRow.state == .current, tableRow.row.fixable, !course.isKeptForReference,
                  let title = SiteHealthRepair.buttonTitle(for: [finding(for: tableRow.row)]) {
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 8) {
                    Text(tableRow.problem)
                    repairButton(title, for: tableRow)
                }
                VStack(alignment: .leading, spacing: 4) {
                    Text(tableRow.problem)
                        .lineLimit(nil)
                    // A push button's title stays on one line. Where the
                    // column is narrower than that, the title is written out
                    // over more lines without the shape, so it is never cut.
                    ViewThatFits(in: .horizontal) {
                        repairButton(title, for: tableRow)
                        repairWords(title, for: tableRow)
                    }
                }
            }
        } else {
            Text(tableRow.problem)
                .lineLimit(nil)
        }
    }

    /// Puts a problem right. In a table a button's plain style is words with
    /// no shape (#1255). The HIG says nothing of a button in a table's row; its
    /// Buttons page says only that "The standard button type in macOS is known
    /// as a push button."
    func repairButton(_ title: String, for tableRow: ProblemsTableRow) -> some View {
        return Button(title) {
            pressRepair(for: tableRow)
        }
        .buttonStyle(.bordered)
        .controlSize(.small)
        .disabled(workspace.folderIsAway)
        .accessibilityIdentifier("problemRepair-\(tableRow.id)")
    }

    /// The same button in the table's plain style, whose title may take
    /// several lines.
    func repairWords(_ title: String, for tableRow: ProblemsTableRow) -> some View {
        return Button {
            pressRepair(for: tableRow)
        } label: {
            Text(title)
                .lineLimit(nil)
        }
        .controlSize(.small)
        .disabled(workspace.folderIsAway)
        .accessibilityIdentifier("problemRepair-\(tableRow.id)")
    }

    func pressRepair(for tableRow: ProblemsTableRow) {
        workspace.whenTheFolderIsThere {
            repair(finding(for: tableRow.row))
        }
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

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
                of: tableRow.row, page: tableRow.page, lastSeen: dateText(tableRow.row.lastSeen ?? .distantPast)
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
            VSplitView {
                list
                    .frame(maxWidth: .infinity, minHeight: 130, maxHeight: .infinity)
                    .layoutPriority(1)
                // The list has the height to spare; the explanation opens at its
                // least, which holds an ordinary problem whole.
                explanationPane
                    .frame(maxWidth: .infinity, minHeight: 180, maxHeight: .infinity)
            }
            .onCopyCommand(perform: copyCommand)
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

    /// The problems, one in a row.
    var list: some View {
        Table(tableRows, selection: $chosenID, sortOrder: $sortOrder) {
            TableColumn(SectionProblemsWording.columnIncluded) { tableRow in
                Toggle(SectionProblemsWording.columnIncluded, isOn: tickBinding(for: tableRow.id))
                    .labelsHidden()
                    .accessibilityIdentifier("problemTick-\(tableRow.id)")
            }
            .width(54)
            TableColumn(SectionProblemsWording.columnKind, value: \ProblemsTableRow.kindLabel)
                .width(min: 110, ideal: 150)
            TableColumn(SectionProblemsWording.columnPage, value: \ProblemsTableRow.page)
                .width(min: 110, ideal: 160)
            TableColumn(SectionProblemsWording.columnProblem) { tableRow in
                problemCell(tableRow)
            }
            .width(min: 180, ideal: 260)
            TableColumn(SectionProblemsWording.columnFirstFound, value: \ProblemsTableRow.firstFound) { tableRow in
                Text(dateText(tableRow.firstFound))
            }
            .width(min: 90, ideal: 165)
        }
        .accessibilityIdentifier("problemsTable")
    }

    /// The chosen problem, set out like Plantoir's messages (ruling 306.2).
    /// It is one thing to VoiceOver, read from the sentence in bold to the
    /// last line, and the Tab key goes to it from the list.
    var explanationPane: some View {
        ScrollView {
            if let explanation {
                VStack(alignment: .leading, spacing: 10) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(explanation.whatWentWrong)
                            .font(.headline)
                        Text(explanation.place)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                    }
                    ForEach(explanation.paragraphs, id: \.self) { paragraph in
                        Text(paragraph)
                    }
                    if let lastFound = explanation.lastFound {
                        Text(lastFound)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                    }
                }
                .frame(maxWidth: 560, alignment: .leading)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("problemExplanation")
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal)
                .padding(.vertical, 12)
            }
        }
        .focusable()
    }

    /// Edit ▸ Copy: the chosen problem's place and every paragraph (ruling
    /// 306.4), or nil, which dims it, when the list is empty.
    var copyCommand: (() -> [NSItemProvider])? {
        guard let explanation else {
            return nil
        }
        return {
            return [NSItemProvider(object: explanation.copied as NSString)]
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

    @ViewBuilder
    func problemCell(_ tableRow: ProblemsTableRow) -> some View {
        HStack(spacing: 8) {
            if tableRow.state == .fixedInTheSource {
                Text(tableRow.problem)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("problemFixedInTheSource-\(tableRow.id)")
            } else {
                Text(tableRow.problem)
                    .lineLimit(3)
            }
            if tableRow.state == .current, tableRow.row.fixable, !course.isKeptForReference,
               let title = SiteHealthRepair.buttonTitle(for: [finding(for: tableRow.row)]) {
                Button(title) {
                    workspace.whenTheFolderIsThere {
                        repair(finding(for: tableRow.row))
                    }
                }
                .controlSize(.small)
                .disabled(workspace.folderIsAway)
            }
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

    func dateText(_ date: Date) -> String {
        if date == .distantPast {
            return ""
        }
        return date.formatted(date: .abbreviated, time: .shortened)
    }
}

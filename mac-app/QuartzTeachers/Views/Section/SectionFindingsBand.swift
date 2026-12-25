import SwiftUI

/// The band at the top of a section's page that says what its last build
/// found (#991): new problems, and links to pages students cannot see. One
/// line each, the problems first, with what to do about it at the right.
///
/// It takes the place of an alert and of a sheet that opened by themselves.
/// Nothing here is worked out while it is drawn: both sentences come from the
/// store and the section's page, which read them when a build says so.
///
/// No `fixedSize` on either sentence, for the reason
/// `ScheduledPublishNoticeView` gives: a split view measures its column by
/// proposing next to no width.
struct SectionFindingsBand: View {

    // MARK: - Stored properties

    /// `sectionProblems.words.bandOne` or `bandSeveral`, or nil for no line.
    let problemsLine: String?

    /// `linksChecklist.wording.bandOne` or `band`, or nil for no line.
    let hiddenPagesLine: String?

    /// False while the menu item for the same list is greyed
    /// (`WorkspaceModel.startOfYearGroupWaits`).
    let canReview: Bool

    /// False while the folder the answer is kept in is on a drive that is not
    /// connected (#1068, ruling 225.5).
    var canDismissHiddenPages: Bool = true

    let showProblems: () -> Void
    let dismissProblems: () -> Void
    let reviewHiddenPages: () -> Void
    let dismissHiddenPages: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            if let problemsLine {
                line(
                    problemsLine,
                    symbol: "exclamationmark.triangle",
                    symbolStyle: StatusColour.warning.style,
                    identifier: "newProblemsLine"
                ) {
                    Button(SectionProblemsWording.show) {
                        showProblems()
                    }
                    .accessibilityIdentifier("newProblemsShow")
                    Button(SectionProblemsWording.dismiss) {
                        dismissProblems()
                    }
                    .accessibilityIdentifier("newProblemsDismiss")
                }
            }
            if let hiddenPagesLine {
                line(
                    hiddenPagesLine,
                    symbol: "info.circle",
                    symbolStyle: AnyShapeStyle(.secondary),
                    identifier: "hiddenPagesLine"
                ) {
                    Button(LinksChecklistWording.review) {
                        reviewHiddenPages()
                    }
                    .disabled(!canReview)
                    .accessibilityIdentifier("hiddenPagesReview")
                    Button(SectionProblemsWording.dismiss) {
                        dismissHiddenPages()
                    }
                    .disabled(!canDismissHiddenPages)
                    .accessibilityIdentifier("hiddenPagesDismiss")
                }
            }
        }
    }

    // MARK: - Functions

    /// One line: its symbol, its sentence and its buttons, over a divider —
    /// the arrangement of the other notices above a section's tabs.
    private func line(
        _ sentence: String, symbol: String, symbolStyle: some ShapeStyle, identifier: String,
        @ViewBuilder buttons: () -> some View
    ) -> some View {
        VStack(spacing: 0) {
            HStack(alignment: .firstTextBaseline) {
                Image(systemName: symbol)
                    .foregroundStyle(symbolStyle)
                    // Decorative: the sentence beside it says it all (#993, D20).
                    .accessibilityHidden(true)
                Text(sentence)
                    .font(.callout)
                Spacer()
                buttons()
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier(identifier)
            Divider()
        }
    }
}

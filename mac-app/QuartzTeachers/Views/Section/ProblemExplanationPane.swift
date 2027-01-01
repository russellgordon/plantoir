import SwiftUI

/// The chosen problem under the list on the Problems tab, set out like
/// Plantoir's messages (#1235, ruling 306.2). It is one thing to VoiceOver,
/// read from the sentence in bold to the last line.
///
/// The Tab key goes to it from the list, and the keyboard scrolls a long one:
/// HIG, Accessibility: "Let people use the keyboard alone to navigate and
/// interact with your app." A SwiftUI scroll view that has the keyboard does
/// not move for the arrow keys by itself (measured in
/// `ProblemExplanationPaneTests`), so the keys are answered here.
struct ProblemExplanationPane: View {

    // MARK: - Types

    /// How far the words are scrolled, and how far they can be.
    struct Scrolled: Equatable {

        // MARK: - Stored properties

        var top: CGFloat = 0
        var paneHeight: CGFloat = 0
        var wordsHeight: CGFloat = 0

        // MARK: - Functions

        /// Where `key` scrolls to, or nil for a key that does not scroll.
        func top(after key: KeyEquivalent) -> CGFloat? {
            let line: CGFloat = 20
            let last: CGFloat = max(0, wordsHeight - paneHeight)
            var wanted: CGFloat
            switch key {
            case .upArrow:
                wanted = top - line
            case .downArrow:
                wanted = top + line
            case .pageUp:
                // A page keeps one line of the page before in sight.
                wanted = top - (paneHeight - line)
            case .pageDown:
                wanted = top + (paneHeight - line)
            case .home:
                wanted = 0
            case .end:
                wanted = last
            default:
                return nil
            }
            wanted = min(max(0, wanted), last)
            return wanted
        }
    }

    // MARK: - Stored properties

    let explanation: ProblemExplanation

    @State var position: ScrollPosition = ScrollPosition(edge: .top)

    @State var scrolled: Scrolled = Scrolled()

    // MARK: - Body

    var body: some View {
        ScrollView {
            words
                .frame(maxWidth: 560, alignment: .leading)
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("problemExplanation")
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal)
                .padding(.vertical, 12)
        }
        .scrollPosition($position)
        .onScrollGeometryChange(for: Scrolled.self) { geometry in
            return Scrolled(
                top: geometry.contentOffset.y,
                paneHeight: geometry.containerSize.height,
                wordsHeight: geometry.contentSize.height
            )
        } action: { _, now in
            scrolled = now
        }
        .focusable()
        .onKeyPress(phases: [.down, .repeat]) { press in
            guard let top = scrolled.top(after: press.key) else {
                return .ignored
            }
            position.scrollTo(y: top)
            return .handled
        }
    }

    var words: some View {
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
    }
}

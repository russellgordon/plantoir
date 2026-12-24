import SwiftUI

/// The top of a task's panel when the website builder could not be used
/// (#969): what happened as the heading, then a short paragraph each for
/// what became of the course and what to do. The raw output stays behind
/// "Show details", below.
struct BuilderTroubleView: View {

    // MARK: - Stored properties

    let trouble: BuilderTrouble
    let task: BuilderTrouble.Task

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(alignment: .firstTextBaseline, spacing: 6) {
                Image(systemName: StatusColour.blocking.filledSymbolName)
                    .foregroundStyle(StatusColour.blocking.style)
                    .accessibilityHidden(true)
                Text(trouble.title)
                    .accessibilityIdentifier("builderTroubleTitle")
            }
            .font(.headline)
            ForEach(trouble.paragraphs(for: task), id: \.self) { paragraph in
                Text(paragraph)
            }
        }
    }
}

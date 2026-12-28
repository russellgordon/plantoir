import SwiftUI

/// "Waiting for Obsidian to close" (#1008, prototype page four, drawing
/// 33b): Obsidian was asked to quit and has not yet, so a question of its
/// own may be on screen. The sheet goes by itself when Obsidian closes, and
/// Cancel leaves the course unopened (HIG, Progress indicators: "If people
/// can interrupt a process without causing negative side effects, include a
/// Cancel button").
struct ObsidianWaitingSheet: View {

    // MARK: - Stored properties

    let courseCode: String
    let cancel: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 8) {
                ProgressView()
                    .controlSize(.small)
                    // Decorative: the sentence beside it says what is
                    // being waited for.
                    .accessibilityHidden(true)
                Text(ObsidianClosingWording.filling(ObsidianWaitingWording.waitingMessage, course: courseCode))
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("obsidianWaitingMessage")
            }
            HStack {
                DialogHelpButton(.writeInObsidian)
                Spacer()
                Button(ObsidianWaitingWording.cancel, role: .cancel, action: cancel)
                    .keyboardShortcut(.cancelAction)
                    .accessibilityIdentifier("obsidianWaitingCancelButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(ObsidianWaitingWording.waitingTitle)
        .frame(width: 380)
    }
}

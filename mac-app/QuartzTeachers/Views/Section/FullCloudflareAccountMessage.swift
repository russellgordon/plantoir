import AppKit
import SwiftUI

/// What the deploy panel needs to say that Cloudflare has no room (#723,
/// rulings 103 and 244.1; `shared-rules.json` →
/// `fullCloudflareAccount.message`). Only a section's deploy has one: a
/// preview and the sharing of unit plans show what they always did.
struct FullCloudflareAccountPanel {

    // MARK: - Stored properties

    /// The section's whole deploy, with one destination or several.
    let deployRun: MultiDestinationDeployRunner

    let workingFolder: URL

    /// Done: hides this ending.
    let done: () -> Void

    // MARK: - Functions

    /// The paragraphs under the message's title, or nil when the panel shows
    /// anything else: only for a deploy that Cloudflare refused for want of
    /// room, never one that was stopped or one that reached another of its
    /// destinations. `shown` is the runner whose ending the panel draws.
    func paragraphs(shown: ScriptRunner) -> String? {
        if shown.isRunning || shown.isBetweenPhases {
            return nil
        }
        if deployRun.legs.count > 1 && deployRun.isRunning {
            return nil
        }
        guard let exitCode = shown.lastExitCode, exitCode != 0 else {
            return nil
        }
        if shown.wasCancelled || shown.wasStoppedByUser || shown.wasClosedForADeploy {
            return nil
        }
        if deployRun.wasCancelled || deployRun.wasStoppedByUser || deployRun.outcome.anySucceeded {
            return nil
        }
        guard let explanation = shown.failureExplanation else {
            return nil
        }
        // As much of the output as `failureExplanation` reads.
        if !FailureExplainer.cloudflareAccountIsFull(in: shown.transcript.recentText(maximumCharacters: 8000)) {
            return nil
        }
        return explanation
    }
}

/// The message: its title in place of the panel's heading and outcome mark,
/// the paragraphs in the ordinary text colour, and three buttons.
struct FullCloudflareAccountMessage: View {

    // MARK: - Types

    /// The three buttons, in their order.
    nonisolated enum Choice: CaseIterable, Sendable {
        case openCloudflare
        case deleteAnOldWebsite
        case done

        // MARK: - Computed properties

        var title: String {
            switch self {
            case .openCloudflare:
                return FullCloudflareAccountWording.openCloudflareButton
            case .deleteAnOldWebsite:
                return FullCloudflareAccountWording.deleteAnOldWebsiteButton
            case .done:
                return FullCloudflareAccountWording.doneButton
            }
        }

        var identifier: String {
            switch self {
            case .openCloudflare:
                return "fullAccountOpenCloudflare"
            case .deleteAnOldWebsite:
                return "fullAccountDeleteAnOldWebsite"
            case .done:
                return "fullAccountDone"
            }
        }
    }

    // MARK: - Stored properties

    let paragraphs: String
    let done: () -> Void

    @State var deleting: DeletingAnOldWebsite

    static let defaultChoice: Choice = Choice.done

    // MARK: - Initializer

    init(paragraphs: String, workingFolder: URL, done: @escaping () -> Void) {
        self.paragraphs = paragraphs
        self.done = done
        _deleting = State(initialValue: DeletingAnOldWebsite(workingFolder: workingFolder))
    }

    // MARK: - Body

    var body: some View {
        // No `fixedSize` on these texts: a split-view column measures this
        // panel (`ProgressViewSizeTests`).
        VStack(alignment: .leading, spacing: 10) {
            Text(FullCloudflareAccountWording.messageTitle)
                .font(.headline)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier("fullAccountTitle")
            Text(paragraphs)
                .accessibilityIdentifier("failureExplanation")
            HStack(spacing: 8) {
                Spacer()
                ForEach(Choice.allCases, id: \.self) { (choice: Choice) in
                    Button(choice.title) {
                        press(choice)
                    }
                    .defaultButton(
                        isEnabled: isEnabled(choice),
                        isTheDefault: choice == FullCloudflareAccountMessage.defaultChoice
                    )
                    .accessibilityIdentifier(choice.identifier)
                }
            }
        }
        .task {
            await deleting.readTheList()
        }
        .deletingAnOldWebsiteSheets(deleting)
    }

    // MARK: - Functions

    /// Greyed, not refused: Delete an Old Website… when the list would be
    /// empty.
    func isEnabled(_ choice: Choice) -> Bool {
        if choice == .deleteAnOldWebsite {
            return deleting.canOpenTheList
        }
        return true
    }

    func press(_ choice: Choice) {
        switch choice {
        case .openCloudflare:
            if let address = URL(string: FullCloudflareAccountWording.openCloudflareAddress) {
                NSWorkspace.shared.open(address)
            }
        case .deleteAnOldWebsite:
            Task {
                await deleting.openFromTheMessage()
            }
        case .done:
            done()
        }
    }
}

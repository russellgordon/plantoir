import Foundation
import Observation

/// What is known about the two saved tokens, as one value.
nonisolated struct SavedDeployTokens: Equatable, Sendable {

    // MARK: - Stored properties

    var cloudflare: DeployAccountNeed.TokenState
    var netlify: DeployAccountNeed.TokenState

    /// Nobody has answered yet, or nobody can be asked (a deploy that runs by
    /// itself, outside the app): greys nothing.
    static let unknown: SavedDeployTokens = SavedDeployTokens(cloudflare: .unknown, netlify: .unknown)

    // MARK: - Functions

    func state(of destination: DeployTokenDestination) -> DeployAccountNeed.TokenState {
        switch destination {
        case .cloudflare:
            return cloudflare
        case .netlify:
            return netlify
        }
    }
}

/// The last answer kept about each saved token (#1129), so Deploy can be
/// greyed without asking anyone when a screen is drawn.
///
/// Read with `deploy.sh --token saved`, which asks the token store alone: no
/// request, and the token itself is not read. Read when a working folder
/// opens, and before and after a deploy; the Settings pane hands over every
/// answer it gets (`contracts/shared-rules.json` → `deployTokens.deployGreyed`).
@MainActor
@Observable
final class DeployTokenStates {

    // MARK: - Stored properties

    static let shared: DeployTokenStates = DeployTokenStates()

    private(set) var tokens: SavedDeployTokens = .unknown

    /// Counts what the Settings pane has said, so a reading that began before
    /// a token was changed there never lands on top of the change.
    @ObservationIgnored private var timesLearned: Int = 0

    /// Run instead of the real launcher by a test.
    @ObservationIgnored var runLauncher: (URL, [String]) async -> DeployTokenAnswer? = { folder, arguments in
        // Under the unit tests nobody asks this Mac's own token store.
        if ProblemReportStore.isRunningTests {
            return nil
        }
        return await DeployTokenLauncher.run(workingFolder: folder, arguments: arguments, input: nil)
    }

    // MARK: - Functions

    /// Asks the token store about both tokens.
    func read(in folder: URL) async {
        let launcher: URL = folder.appendingPathComponent(DeployCommand.scriptName)
        if !FileManager.default.fileExists(atPath: launcher.path) {
            return
        }
        for destination in DeployTokenDestination.allCases {
            let learnedBefore: Int = timesLearned
            let arguments: [String] = DeployTokenLauncher.arguments(
                action: "saved", destination: destination, accountID: ""
            )
            guard let answer = await runLauncher(folder, arguments) else {
                continue
            }
            if learnedBefore == timesLearned {
                keep(answer, for: destination)
            }
        }
    }

    /// Takes an answer the Settings pane got.
    func learn(_ answer: DeployTokenAnswer, for destination: DeployTokenDestination) {
        timesLearned += 1
        keep(answer, for: destination)
    }

    private func keep(_ answer: DeployTokenAnswer, for destination: DeployTokenDestination) {
        let state: DeployAccountNeed.TokenState = DeployTokenStates.state(
            after: answer, from: tokens.state(of: destination)
        )
        var changed: SavedDeployTokens = tokens
        switch destination {
        case .cloudflare:
            changed.cloudflare = state
        case .netlify:
            changed.netlify = state
        }
        if changed != tokens {
            tokens = changed
        }
    }

    /// What is known after an answer, given what was known before it. The
    /// store saying a token is there takes back no refusal, and no answer
    /// changes nothing, except that a token now said to be there is no longer
    /// said to be missing.
    nonisolated static func state(
        after answer: DeployTokenAnswer,
        from before: DeployAccountNeed.TokenState
    ) -> DeployAccountNeed.TokenState {
        if answer.answer == DeployTokenAnswer.notCheckedWord && before == .refused {
            return .refused
        }
        let state: DeployAccountNeed.TokenState = DeployAccountNeed.tokenState(from: answer)
        if state != .unknown {
            return state
        }
        if answer.saved && before == .notSaved {
            return .unknown
        }
        return before
    }
}

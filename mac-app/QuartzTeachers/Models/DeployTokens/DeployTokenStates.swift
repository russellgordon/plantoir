import Foundation
import Observation

/// What is known about the saved tokens, as one value.
nonisolated struct SavedDeployTokens: Equatable, Sendable {

    // MARK: - Stored properties

    var cloudflare: DeployAccountNeed.TokenState
    var netlify: DeployAccountNeed.TokenState
    var github: DeployAccountNeed.TokenState = .unknown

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
        case .github:
            return github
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
///
/// That a token is known not to work is remembered across a quit (ruling 209):
/// one word for each service in the app's own preferences, beside the token's
/// end date (`deployGreyed.remembered`). Never the token, and no other state.
@MainActor
@Observable
final class DeployTokenStates {

    // MARK: - Stored properties

    /// Remembers nothing under the unit tests, so no test leaves a word in
    /// this Mac's own preferences.
    static let shared: DeployTokenStates = DeployTokenStates(
        keptIn: ProblemReportStore.isRunningTests ? nil : PlantoirDefaults.shared
    )

    /// Where a token known not to work is remembered; nil to remember nothing.
    /// Read by an assistant's own process and written by the app alone.
    @ObservationIgnored private let store: UserDefaults?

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

    // MARK: - Computed properties

    /// Whether anything is remembered across a quit.
    var remembers: Bool {
        return store != nil
    }

    // MARK: - Initializer

    /// Begins with what `store` remembers, so Deploy is grey at once.
    init(keptIn store: UserDefaults? = nil) {
        self.store = store
        bringInWhatIsKept()
    }

    // MARK: - Functions

    /// The key that remembers one service's token as not working
    /// (`deployGreyed.remembered.keys`).
    nonisolated static func key(for destination: DeployTokenDestination) -> String {
        switch destination {
        case .cloudflare:
            return "cloudflareTokenNotWorking"
        case .netlify:
            return "netlifyTokenNotWorking"
        case .github:
            return "githubTokenNotWorking"
        }
    }

    /// The two states that are remembered: the token is there and is known
    /// not to work.
    nonisolated static func isRemembered(_ state: DeployAccountNeed.TokenState) -> Bool {
        return state == .refused || state == .cannotUseAccount
    }

    /// Takes what is remembered now. A refusal not remembered any more has
    /// been taken back, by another process of Plantoir's.
    private func bringInWhatIsKept() {
        guard let store else {
            return
        }
        for destination in DeployTokenDestination.allCases {
            let word: String = store.string(forKey: DeployTokenStates.key(for: destination)) ?? ""
            if let kept = DeployAccountNeed.TokenState(rawValue: word), DeployTokenStates.isRemembered(kept) {
                change(to: kept, for: destination)
            } else if DeployTokenStates.isRemembered(tokens.state(of: destination)) {
                change(to: .unknown, for: destination)
            }
        }
    }

    /// Remembers a state, or forgets the last one remembered. Never in an
    /// assistant's own process (`--mcp-stdio`): the app may have learned
    /// something newer while that process was asking.
    private func remember(_ state: DeployAccountNeed.TokenState, for destination: DeployTokenDestination) {
        guard let store else {
            return
        }
        if AssistMCPServer.isServing {
            return
        }
        let key: String = DeployTokenStates.key(for: destination)
        if !DeployTokenStates.isRemembered(state) {
            if store.object(forKey: key) != nil {
                store.removeObject(forKey: key)
            }
        } else if store.string(forKey: key) != state.rawValue {
            store.set(state.rawValue, forKey: key)
        }
    }

    /// The stored Cloudflare Account ID changed: a token that could not use
    /// the old account is a saved one again. A refused token stays refused.
    func accountIDChanged() {
        if tokens.cloudflare == .cannotUseAccount {
            change(to: .saved, for: .cloudflare)
            remember(.saved, for: .cloudflare)
        }
    }

    /// Asks the token store about each token, beginning from what is
    /// remembered now: an assistant's own process may have started before the
    /// app learned it.
    func read(in folder: URL) async {
        bringInWhatIsKept()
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
        change(to: state, for: destination)
        remember(state, for: destination)
    }

    private func change(to state: DeployAccountNeed.TokenState, for destination: DeployTokenDestination) {
        var changed: SavedDeployTokens = tokens
        switch destination {
        case .cloudflare:
            changed.cloudflare = state
        case .netlify:
            changed.netlify = state
        case .github:
            changed.github = state
        }
        if changed != tokens {
            tokens = changed
        }
    }

    /// What is known after an answer, given what was known before it. The
    /// store saying a token is there takes back neither remembered state, and no answer
    /// changes nothing, except that a token now said to be there is no longer
    /// said to be missing.
    nonisolated static func state(
        after answer: DeployTokenAnswer,
        from before: DeployAccountNeed.TokenState
    ) -> DeployAccountNeed.TokenState {
        if answer.answer == DeployTokenAnswer.notCheckedWord && isRemembered(before) {
            return before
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

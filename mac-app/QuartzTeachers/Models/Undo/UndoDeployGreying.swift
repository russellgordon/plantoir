import Foundation
import Synchronization
import Network
import Security

/// What the Edit menu knows beforehand about a deploy's web-host legs
/// (#1071 D5): whether this Mac is connected to the internet, whether a
/// host's token is in Settings ▸ Deploying, and the time now. Each answers
/// nil when it cannot tell yet, and nil never greys: the item is offered and
/// the move finds the truth. Read off the main actor at the menu's refresh
/// points; none of them reads a host or waits.
nonisolated struct UndoDeployFacts: Sendable {

    // MARK: - Stored properties

    let isConnected: @Sendable () -> Bool?

    /// Whether the token for `destination` (`UndoDeployStep.webHosts`)
    /// is saved; presence only, never the token itself.
    let hasToken: @Sendable (_ destination: String) -> Bool?

    /// The time now, or nil when it cannot tell (Netlify's 30 days are
    /// then not judged).
    let now: @Sendable () -> Date?

    // MARK: - Computed properties

    /// The app's own: the system's path monitor, the Keychain items
    /// Settings ▸ Deploying keeps, and the clock. Under the test host it
    /// knows nothing, so no test reads this Mac's Keychain, network or
    /// clock (as `RealHome` keeps tests out of the real home folder).
    static var live: UndoDeployFacts {
        if RealHome.isInsideTestBundle {
            return knowsNothing
        }
        return UndoDeployFacts(
            isConnected: { () -> Bool? in
                return UndoDeployNetwork.shared.isConnected()
            },
            hasToken: { (destination: String) -> Bool? in
                return UndoDeployTokens.isSaved(for: destination)
            },
            now: { () -> Date? in
                return Date()
            }
        )
    }

    /// Every fact "cannot tell": nothing is greyed by them.
    static var knowsNothing: UndoDeployFacts {
        return UndoDeployFacts(
            isConnected: { () -> Bool? in
                return nil
            },
            hasToken: { (_: String) -> Bool? in
                return nil
            },
            now: { () -> Date? in
                return nil
            }
        )
    }
}

/// The reason line under a greyed Undo Deploy or Redo Deploy, from the
/// facts known now (`undo.deployStep.greyed`): the first web-host leg in
/// the step's order that has one gives the one line; a folder leg needs
/// none of these. The words are D2's (`UndoDeployStep.greyedReason`).
nonisolated enum UndoDeployGreying {

    // MARK: - Functions

    /// The line for `step` going `direction`, or nil when nothing known
    /// beforehand stops it (and for any step that is not a deploy).
    static func reason(of step: UndoStep, direction: UndoDirection, facts: UndoDeployFacts) -> String? {
        if step.action?.key != UndoDeployOffer.deployActionKey {
            return nil
        }
        let redo: Bool = direction == .forward
        // Asked once for the step, and only when a web-host leg needs it.
        var connected: Bool? = nil
        var connectedAsked: Bool = false
        var now: Date? = nil
        var nowAsked: Bool = false
        for op in step.ops where op.knownKind == .external {
            guard let target = op.target,
                  let destination = UndoDeployStep.destination(ofTarget: target),
                  UndoDeployStep.webHosts.contains(destination) else {
                continue
            }
            let section: Int = UndoDeployStep.sectionNumber(ofTarget: target) ?? step.section ?? 1
            if !connectedAsked {
                connected = facts.isConnected()
                connectedAsked = true
            }
            // The token is asked only when connected: offline says so first.
            var tokenInSettings: Bool = true
            if connected != false {
                tokenInSettings = facts.hasToken(destination) ?? true
            }
            if !nowAsked {
                now = facts.now()
                nowAsked = true
            }
            // With no time known, the earlier version's age is not judged.
            var beforeCreated: Date? = nil
            if now != nil {
                beforeCreated = madeAt(op.beforeCreated)
            }
            let situation: UndoDeployStep.Situation = UndoDeployStep.Situation(
                connected: connected ?? true,
                tokenInSettings: tokenInSettings,
                beforeCreated: beforeCreated,
                // Known only by reading the host, which the menu never does
                // (D4a): a Redo found changed since is refused when chosen.
                changedAfterTheUndo: false,
                now: now ?? Date()
            )
            if let line = UndoDeployStep.greyedReason(
                destination: destination, redo: redo, section: section, situation: situation
            ) {
                return line
            }
        }
        return nil
    }

    /// The date `deploy.py` wrote for Netlify's earlier version (ISO 8601,
    /// with or without fractions of a second), or nil.
    static func madeAt(_ text: String?) -> Date? {
        guard let text else {
            return nil
        }
        let withFractions: ISO8601DateFormatter = ISO8601DateFormatter()
        withFractions.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let date = withFractions.date(from: text) {
            return date
        }
        let plain: ISO8601DateFormatter = ISO8601DateFormatter()
        plain.formatOptions = [.withInternetDateTime]
        return plain.date(from: text)
    }
}

/// Whether a host's token is in the Keychain item Settings ▸ Deploying
/// keeps (the store `deploy.sh` and D4a read). Presence only: the query
/// asks for the item's attributes, never its secret, and is told never to
/// show anything, so a locked Keychain answers "cannot tell" at once rather
/// than asking to be opened.
nonisolated enum UndoDeployTokens {

    // MARK: - Functions

    /// The Keychain service for `destination`'s token, or nil.
    static func service(for destination: String) -> String? {
        if destination == "netlify" {
            return UndoWebsiteHostOverHTTPS.netlifyTokenService
        }
        if destination == "cloudflare_pages" {
            return UndoWebsiteHostOverHTTPS.cloudflareTokenService
        }
        if destination == "github_pages" {
            return UndoWebsiteHostOverHTTPS.githubTokenService
        }
        return nil
    }

    /// True when saved, false when not, nil when the Keychain cannot say
    /// without asking (locked, or refused).
    static func isSaved(for destination: String) -> Bool? {
        guard let service = service(for: destination) else {
            return nil
        }
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: RealHome.accountName,
            kSecMatchLimit as String: kSecMatchLimitOne,
            kSecReturnAttributes as String: true,
            kSecUseAuthenticationUI as String: kSecUseAuthenticationUIFail
        ]
        var found: CFTypeRef? = nil
        let status: OSStatus = SecItemCopyMatching(query as CFDictionary, &found)
        if status == errSecSuccess {
            return true
        }
        if status == errSecItemNotFound {
            return false
        }
        return nil
    }
}

/// This Mac's connection to the internet, as the system's own path monitor
/// last said (never a ping, never a timed wait). Started at its first
/// reading; until the system's first answer it cannot tell (nil). Each
/// change is posted as a refresh point of the Edit menu.
nonisolated final class UndoDeployNetwork: Sendable {

    // MARK: - Stored properties

    static let shared: UndoDeployNetwork = UndoDeployNetwork()

    /// The last answer and the watch, under one lock: the menu reads from
    /// any thread while the watch records.
    struct State: Sendable {

        // MARK: - Stored properties

        var connected: Bool? = nil

        var watching: Task<Void, Never>? = nil
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    /// The last answer, read at once; starts the watch the first time.
    func isConnected() -> Bool? {
        return state.withLock { (network: inout State) -> Bool? in
            if network.watching == nil {
                network.watching = Task.detached { [weak self] in
                    await self?.watch()
                }
            }
            return network.connected
        }
    }

    /// Connected only when the path is satisfied, offline only when it is
    /// unsatisfied; a path that would connect on demand (an on-demand VPN)
    /// or any other state is "cannot tell", which never greys.
    static func connected(from status: NWPath.Status) -> Bool? {
        switch status {
        case .satisfied:
            return true
        case .unsatisfied:
            return false
        case .requiresConnection:
            return nil
        @unknown default:
            return nil
        }
    }

    /// Keeps the system's answer; true when it changed.
    private func record(_ now: Bool?) -> Bool {
        return state.withLock { (network: inout State) -> Bool in
            let changed: Bool = network.connected != now
            network.connected = now
            return changed
        }
    }

    /// Follows the system's answers for as long as the app runs.
    private func watch() async {
        let monitor: NWPathMonitor = NWPathMonitor()
        for await path in monitor {
            if record(UndoDeployNetwork.connected(from: path.status)) {
                NotificationCenter.default.post(name: UndoMenuReading.networkChanged, object: nil)
            }
        }
    }
}

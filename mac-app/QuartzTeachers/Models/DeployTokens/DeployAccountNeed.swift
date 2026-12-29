import Foundation

/// What a deploy needs from Plantoir's Settings and does not have, so Deploy
/// is greyed and a banner says why (#1129). One rule for Deploy, a deploy set
/// for later and an assistant's deploy: `contracts/shared-rules.json` →
/// `deployTokens.deployGreyed`, whose every case `DeployAccountNeedTests`
/// runs. Nothing here asks the network.
nonisolated struct DeployAccountNeed: Equatable, Sendable {

    // MARK: - Stored properties

    /// What the last answer said about a saved token.
    enum TokenState: String, Equatable, Sendable {
        case saved
        case notSaved
        case refused
        /// Not asked yet, or no answer: never greys Deploy.
        case unknown
        /// The token works, but not for the account in Settings (ruling 209).
        case cannotUseAccount
    }

    /// What is short, by its key in `deployGreyed.banners`.
    enum Kind: String, CaseIterable, Equatable, Sendable {
        case accountAndTokenMissing
        case accountIDMissing
        case tokenMissing
        case accountIDNotRight
        case tokenNotAccepted
        case tokenCannotUseAccount
        case bothMissing
    }

    let kind: Kind
    let destination: DeployTokenDestination

    // MARK: - Computed properties

    var title: String {
        return DeployTokenWording.filled(DeployAccountNeed.words(for: kind).title, ["service": destination.serviceName])
    }

    var message: String {
        return DeployTokenWording.filled(DeployAccountNeed.words(for: kind).message, ["service": destination.serviceName])
    }

    /// Whether the token is what is short, the Account ID being right.
    var isAboutTheToken: Bool {
        return kind == .tokenMissing || kind == .tokenNotAccepted || kind == .tokenCannotUseAccount
    }

    /// Title and message as one text, for an assistant and for the sheet that
    /// sets a deploy for later (`deployGreyed.rule`).
    var asText: String {
        return title + " " + message.replacingOccurrences(of: "\n\n", with: " ")
    }

    // MARK: - Functions

    /// The same rule, asked of a course's destinations.
    @MainActor
    static func first(
        destinations: [CourseConfiguration.DeployDestination],
        accountID: String,
        tokens: SavedDeployTokens
    ) -> DeployAccountNeed? {
        var types: [String] = []
        for destination in destinations {
            types.append(destination.type)
        }
        return first(
            deployTypes: types, accountID: accountID,
            cloudflareToken: tokens.cloudflare, netlifyToken: tokens.netlify, githubToken: tokens.github
        )
    }

    /// Whether this is what a destination of `type` is short of.
    func isAbout(destinationType type: String) -> Bool {
        return type == destination.deployTargetType
    }

    /// The first thing short, or nil when Deploy may be pressed.
    /// `deployTypes` are the course's destinations in its own order.
    @MainActor
    static func first(
        deployTypes: [String],
        accountID: String,
        cloudflareToken: TokenState,
        netlifyToken: TokenState,
        githubToken: TokenState
    ) -> DeployAccountNeed? {
        let hasNoAccountID: Bool = accountID.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        let deploysToBoth: Bool = deployTypes.contains("cloudflare_pages") && deployTypes.contains("netlify")
        if deploysToBoth && hasNoAccountID && cloudflareToken == .notSaved && netlifyToken == .notSaved {
            return DeployAccountNeed(kind: .bothMissing, destination: .cloudflare)
        }
        for type in deployTypes {
            if type == "cloudflare_pages" {
                if hasNoAccountID {
                    let kind: Kind = cloudflareToken == .notSaved ? .accountAndTokenMissing : .accountIDMissing
                    return DeployAccountNeed(kind: kind, destination: .cloudflare)
                }
                if CourseConfiguration.cloudflareAccountProblem(forID: accountID) != nil {
                    return DeployAccountNeed(kind: .accountIDNotRight, destination: .cloudflare)
                }
                if let need = tokenNeed(cloudflareToken, for: .cloudflare) {
                    return need
                }
            } else if type == "netlify" {
                if let need = tokenNeed(netlifyToken, for: .netlify) {
                    return need
                }
            } else if type == "github_pages" {
                if let need = tokenNeed(githubToken, for: .github) {
                    return need
                }
            }
        }
        return nil
    }

    private static func tokenNeed(_ state: TokenState, for destination: DeployTokenDestination) -> DeployAccountNeed? {
        switch state {
        case .notSaved:
            return DeployAccountNeed(kind: .tokenMissing, destination: destination)
        case .refused:
            return DeployAccountNeed(kind: .tokenNotAccepted, destination: destination)
        case .cannotUseAccount:
            return DeployAccountNeed(kind: .tokenCannotUseAccount, destination: destination)
        case .saved, .unknown:
            return nil
        }
    }

    /// The state the launcher's answer about the SAVED token leaves, never a
    /// refused paste's (`deployGreyed.rule`).
    static func tokenState(from answer: DeployTokenAnswer) -> TokenState {
        switch answer.answer {
        case "notSaved":
            return .notSaved
        case "accepted", DeployTokenAnswer.notCheckedWord:
            return answer.saved ? .saved : .unknown
        case "refused":
            if !answer.saved {
                return .unknown
            }
            return answer.problem == "tokenCannotUseAccount" ? .cannotUseAccount : .refused
        default:
            return .unknown
        }
    }

    /// A banner's title and message before `{service}` is filled in.
    static func words(for kind: Kind) -> (title: String, message: String) {
        switch kind {
        case .accountAndTokenMissing:
            return ("Plantoir needs your Cloudflare account to deploy.", "Add your Account ID and token in Settings.")
        case .accountIDMissing:
            return ("Plantoir needs your Cloudflare Account ID to deploy.", "Add it in Settings.")
        case .tokenMissing:
            return ("Plantoir needs your {service} token to deploy.", "Add it in Settings.")
        case .accountIDNotRight:
            return (
                "The Cloudflare Account ID in Settings isn’t right.",
                "An Account ID is 32 letters and digits."
                    + " Copy it from Cloudflare again and paste it in Settings."
            )
        case .tokenNotAccepted:
            return ("{service} didn’t accept your token.", "It may have expired or been turned off. Change it in Settings.")
        case .tokenCannotUseAccount:
            return ("Your {service} token can’t deploy to your account.", "Change it in Settings.")
        case .bothMissing:
            return ("Plantoir needs your Cloudflare and Netlify accounts to deploy.", "Add them in Settings.")
        }
    }
}

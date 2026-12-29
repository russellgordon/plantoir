import Foundation

/// The words of Course Settings' Account row, of the banner about a custom
/// domain and of a deploy that stops for a token, with the row's rule
/// (`contracts/shared-rules.json` → `deployTokens.accountRow`,
/// `.customAddressNotValid`, `.partWay`).
nonisolated enum DeployAccountWording {

    // MARK: - Stored properties

    static let rowLabel: String = "Account"
    static let rowConnected: String = "{service}, connected"
    static let rowNotSetUp: String = "Not set up"
    static let rowExplanation: String =
        "Plantoir uses one {service} account for all your courses. You set it up once, in Settings."
    static let rowExplanationBoth: String =
        "Plantoir uses one Cloudflare account and one Netlify account for all your courses. You set them up once, in Settings."
    static let rowExplanationButton: String = "About this account"

    static let customAddressTitlePattern: String = "{place}’s custom domain isn’t valid."
    static let customAddressMessage: String =
        "Students cannot reach the website at that address. Correct it in Course Settings."
    static let customAddressButton: String = "Open Course Settings"

    /// The two lines a deploy prints when it stops for want of an account or
    /// a token, `{need}` being what is missing.
    static let partWayLines: [String] = ["Plantoir needs your {need} to deploy.", "Add it in Settings."]

    // MARK: - Functions

    static func customAddressTitle(course: String, section: Int) -> String {
        return DeployTokenWording.filled(customAddressTitlePattern, ["place": "\(course) Section \(section)"])
    }

    /// What the Account row under one web service says, or nil while its
    /// token's state is unknown.
    @MainActor
    static func rowValue(
        for destination: DeployTokenDestination, accountID: String, tokens: SavedDeployTokens
    ) -> String? {
        let need: DeployAccountNeed? = DeployAccountNeed.first(
            deployTypes: [destination.deployTargetType], accountID: accountID,
            cloudflareToken: tokens.cloudflare, netlifyToken: tokens.netlify, githubToken: tokens.github
        )
        if need != nil {
            return rowNotSetUp
        }
        if tokens.state(of: destination) != .saved {
            return nil
        }
        return DeployTokenWording.filled(rowConnected, ["service": destination.serviceName])
    }

    /// What the row's info button says: its own service, or both services
    /// when the course deploys to both. GitHub's row always says its own:
    /// the sentence for two names Cloudflare and Netlify.
    @MainActor
    static func rowExplanation(for destination: DeployTokenDestination, deployTypes: [String]) -> String {
        let isOneOfTheTwo: Bool = destination == .cloudflare || destination == .netlify
        if isOneOfTheTwo && deployTypes.contains("cloudflare_pages") && deployTypes.contains("netlify") {
            return rowExplanationBoth
        }
        return DeployTokenWording.filled(rowExplanation, ["service": destination.serviceName])
    }
}

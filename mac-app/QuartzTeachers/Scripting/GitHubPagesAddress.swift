import Foundation

/// How a website's address on GitHub Pages is shown to a teacher (#669:
/// `contracts/shared-rules.json` -> `githubPages.repository.addressRule`): the
/// account in small letters, without https:// and without the last slash.
nonisolated enum GitHubPagesAddress {

    // MARK: - Functions

    static func address(owner: String, repository: String) -> String {
        return owner.lowercased() + ".github.io/" + repository
    }

    /// A finished deploy's address as it is shown: GitHub's by its rule, any
    /// other as it is.
    static func shown(_ siteURL: URL) -> String {
        let whole: String = siteURL.absoluteString
        let start: String = "https://"
        guard let host = siteURL.host, host.hasSuffix(".github.io"), whole.hasPrefix(start) else {
            return whole
        }
        var address: String = String(whole.dropFirst(start.count))
        if address.hasSuffix("/") {
            address.removeLast()
        }
        return address
    }
}

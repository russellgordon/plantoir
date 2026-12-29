import Foundation

/// The quiet line after a deploy to GitHub Pages, which tells every browser
/// to keep a page for ten minutes (#669, ruling 303.4:
/// `contracts/shared-rules.json` -> `githubPages.tenMinutes`).
nonisolated enum GitHubPagesTenMinutes {

    // MARK: - Stored properties

    static let line: String =
        "A page opened just before this deploy may show its old version for up to 10 minutes."

    /// What `deploy.py` puts in front of what a deploy replaced.
    static let replacedMarker: String = "PLANTOIR_DEPLOY_REPLACED:"

    // MARK: - Functions

    /// Whether the line is said: the deploy went to GitHub Pages and put a new
    /// version in place of another. A first deploy has no old page to see.
    static func isShown(deployReplacedLines: [String]) -> Bool {
        for replacedLine in deployReplacedLines {
            guard let marker = replacedLine.range(of: replacedMarker) else {
                continue
            }
            let written: Data = Data(replacedLine[marker.upperBound...].utf8)
            guard let values = try? JSONSerialization.jsonObject(with: written) as? [String: Any] else {
                continue
            }
            if values["destination"] as? String == "github_pages" && values["before"] is String {
                return true
            }
        }
        return false
    }
}

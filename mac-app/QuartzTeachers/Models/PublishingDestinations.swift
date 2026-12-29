import Foundation

/// Where a NEW course deploys, and what a teacher is told while choosing
/// (GitHub #668). Every rule and sentence here is pinned by
/// `contracts/app-rules.json` → `publishingDestinations`, so the Windows app
/// shows the same words and makes the same choice.
///
/// Netlify moved new accounts to a fixed monthly allowance shared by every
/// site on the account, which deploys use up; when it runs out, every site
/// on the account is paused until the next month. So a course made in the
/// new-course window starts on Cloudflare Pages. A course whose file names
/// NO destination still deploys to Netlify — see `whenTheKeyIsAbsent` and
/// `CourseConfiguration.deployTarget` — because every course made before the
/// other destinations existed relies on that.
///
/// The sentences carry no figures (the hosts change them; the dated figures
/// are in documentation/07-deployment.md), say DEPLOY for what spends the
/// allowance (publishing marks a page and costs nothing), and make no claim
/// about Cloudflare's limits on deploys.
enum PublishingDestinations {

    // MARK: - Stored properties

    /// What the new-course window writes as `deploy_target` unless the
    /// teacher picks something else.
    nonisolated static let newCourseDefault: String = "cloudflare_pages"

    /// What a `course_config.json` with no `deploy_target` deploys to. Not
    /// the same as `newCourseDefault`, on purpose: `whyTheyDiffer` in the
    /// contract.
    nonisolated static let whenTheKeyIsAbsent: String = "netlify"

    /// The new-course window's caption over its Deploying section.
    nonisolated static let wizardCaption: String =
        "Cloudflare Pages is the usual choice — change it any time in Course Settings"

    /// Under Cloudflare Pages wherever it is chosen, primary or additional.
    nonisolated static let cloudflareCaption: String =
        "Recommended. Free, with no limit on visitors."

    /// Under GitHub Pages wherever it is chosen, primary or additional
    /// (`sentences.githubPagesCaption`, #669, ruling 303.2).
    nonisolated static let githubPagesCaption: String =
        "Free. The website’s files can be seen by anyone on GitHub. A page you hide later may still be found there."

    /// Under Netlify wherever it is chosen, primary or additional, in the
    /// new-course window and in Course Settings.
    nonisolated static let netlifyNote: String =
        "A note about Netlify’s free plan: Netlify accounts made since September 2025 get a fixed monthly allowance, and every deploy of every section uses part of it. When the allowance runs out, Netlify pauses every site on the account until the next month. Cloudflare Pages’ free plan has no limit on visitors, which is why Plantoir suggests it. If your Netlify account is older than that, or you deploy only now and then, Netlify works well."

    /// The shorter form, in the Schedule a deploy sheet of a course that
    /// deploys to Netlify — a deploy that happens on its own is the easiest
    /// one to forget the cost of.
    nonisolated static let netlifyScheduleNote: String =
        "This course deploys to Netlify. On Netlify’s free plan every deploy uses part of a monthly allowance, and when it runs out Netlify pauses every site on the account until the next month."

    /// The fixed fact about Cloudflare Pages, shown under it whether or not
    /// anything is wrong (`publishingDestinations.sentences.cloudflareSizeNote`, #775).
    nonisolated static let cloudflareSizeNote: String =
        "One thing to know: Cloudflare won’t accept any single file larger than 25 MB. Documents, images, and slide decks are almost always comfortably under that — a long video usually isn’t. Most teachers embed video from YouTube or Vimeo rather than uploading it, which avoids the limit entirely."

    // MARK: - Functions

    /// Whether the Netlify note belongs on screen for these destinations.
    /// An empty primary is a course whose file names none, which deploys to
    /// Netlify.
    static func showsNetlifyNote(primary: String, additional: [String]) -> Bool {
        if primary.isEmpty || primary == "netlify" {
            return true
        }
        for type in additional where type == "netlify" {
            return true
        }
        return false
    }

    /// Whether the Cloudflare caption belongs on screen: wherever Cloudflare
    /// Pages is configured, primary or additional.
    static func showsCloudflareCaption(primary: String, additional: [String]) -> Bool {
        if primary == "cloudflare_pages" {
            return true
        }
        for type in additional where type == "cloudflare_pages" {
            return true
        }
        return false
    }

    /// Whether the GitHub Pages caption belongs on screen: wherever GitHub
    /// Pages is configured, primary or additional.
    static func showsGitHubPagesCaption(primary: String, additional: [String]) -> Bool {
        if primary == "github_pages" {
            return true
        }
        for type in additional where type == "github_pages" {
            return true
        }
        return false
    }

    /// True when the ID is empty once trimmed.
    static func accountIDIsMissing(_ rawID: String) -> Bool {
        return rawID.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }
}

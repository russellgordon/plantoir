import Foundation

/// When a preview may be opened (#1011): on the website builder's own line
/// saying the site has landed, and never on a guess.
///
/// `scripts/build_site.py` prints the line once in a preview, when the site
/// has been built, checked and copied to the section's built folder and its
/// server answers. The rule and its cases are `contracts/app-rules.json` →
/// `previewPorts.theSiteHasLanded`.
enum PreviewLanding {

    // MARK: - Types

    enum NextStep: String {

        /// The site has landed: ask its address.
        case askForTheSite

        /// The line never came, from an older launcher or a site that never
        /// landed: look at the built page once, then ask the address.
        case askWithoutTheLine

        /// Wait for the run to change, or for the quiet bound.
        case wait

        /// The run is over: open nothing.
        case leaveIt
    }

    // MARK: - Stored properties

    /// What the line starts with. Its rest names the course and the section.
    static let marker: String = "PLANTOIR_SITE_LANDED:"

    // MARK: - Functions

    /// What the wait does next.
    ///
    /// - Parameters:
    ///   - launched: whether this run has said its server is launching.
    ///   - landed: whether it has said its site has landed.
    ///   - runIsOver: whether it ended.
    ///   - secondsOfSilence: how long it has said nothing since its server
    ///     started, or nil while the server has not started.
    static func nextStep(
        launched: Bool, landed: Bool, runIsOver: Bool, secondsOfSilence: Int?
    ) -> NextStep {
        if runIsOver {
            return .leaveIt
        }
        if !launched {
            return .wait
        }
        if landed {
            return .askForTheSite
        }
        if let secondsOfSilence, secondsOfSilence >= PreviewReachability.secondsOfSilenceBeforeGivingUp {
            return .askWithoutTheLine
        }
        return .wait
    }
}

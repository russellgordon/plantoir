import Foundation

/// The one reload a preview gets when it was shown before its build landed
/// (#998).
///
/// The preview opens when the website builder says the site has landed
/// (#1011, `PreviewLanding`), and then needs no reload. This is for the run
/// that never said so before it went quiet: an older launcher, or a site
/// whose files are slow to copy. The page is reloaded once, when the line
/// comes after all or the section's built front page changes from what it
/// was before the run (`SectionDetailView.builtIndexWrittenAt`), and not at
/// all if the run ends, is stopped or is replaced first. It used to reload
/// after 900 milliseconds, a guess.
///
/// An older launcher says nothing when it has written the file, so the file
/// is read again at each `pause`: a paced reading of something that cannot
/// announce itself, never a wait for something to settle.
enum PreviewLateBuild {

    // MARK: - Functions

    /// True once the build has landed (reload now); false when the run
    /// stopped being the one this was about, or `limit` passed, first.
    ///
    /// - Parameters:
    ///   - siteAsItWas: when the built front page was written before the run
    ///     started, or nil when it had never been built.
    ///   - whenWritten: reads when it was last written, now.
    ///   - theRunSaysItLanded: whether the run has said its site landed.
    ///   - theRunIsStillTheOne: whether the run the page was shown for is
    ///     still going and still the window's run.
    ///   - limit: how long the reading may go on.
    ///   - now: the clock, so a test can run it without waiting.
    ///   - pause: what to do between readings.
    static func waitForTheBuildToLand(
        siteAsItWas: Date?,
        whenWritten: () -> Date?,
        theRunSaysItLanded: () -> Bool,
        theRunIsStillTheOne: () -> Bool,
        limit: TimeInterval,
        now: () -> Date = { Date() },
        pause: () async -> Void
    ) async -> Bool {
        let began: Date = now()
        while true {
            if !theRunIsStillTheOne() || Task.isCancelled {
                return false
            }
            if theRunSaysItLanded() {
                return true
            }
            if let written = whenWritten(), written != siteAsItWas {
                return true
            }
            if now().timeIntervalSince(began) >= limit {
                return false
            }
            await pause()
        }
    }
}

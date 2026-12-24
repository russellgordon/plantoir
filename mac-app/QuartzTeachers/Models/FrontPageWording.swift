import Foundation

/// What the section window says when it offers to show today's class on the
/// front page (#397).
///
/// Retyped from `contracts/class-planning.json` →
/// `todaysClassOnTheFrontPage.wording` and pinned key by key against it
/// (`TodaysClassOnTheFrontPageTests`), the arrangement `LinksChecklistWording`
/// uses. Plain words only (R14, Russell 2026-09-30): never "transclude",
/// "transclusion" or "embed" — the page every student lands on is "the front
/// page". `plainWordsCheck` in the contract lists the words, and a test scans
/// every filled sentence for them.
nonisolated enum FrontPageWording {

    // MARK: - The question

    static func question(class className: String) -> String {
        return "Show \(className) on the front page?"
    }

    static func because(noun: String, shown: String) -> String {
        return "Today’s \(noun) is published, but the front page still shows \(shown)."
    }

    static let show: String = "Show on Front Page"

    /// The answer that declines (#987, Russell's ruling Q2 on #975): "Not
    /// Now" on an offer Plantoir raised by itself, as this one is when the
    /// teacher presses Preview. It was "Not Today". The decline is still
    /// remembered for the day and the class (`frontPageNotToday`).
    static let notToday: String = "Not Now"

    // MARK: - When nothing was changed

    static let notChangedTitle: String = "The front page was not changed."

    static func noLongerOffered(noun: String) -> String {
        return "The front page or today’s \(noun) changed while you were deciding, so it was left as it is."
    }

    // MARK: - When the page could not be saved

    static let stillShowsLabel: String = "Still shows"

    static let couldNotSaveCause: String =
        "Another program, such as Obsidian or one that syncs your files, was using the page"

    /// Closes the alert, and Escape.
    static let done: String = "Done"

    /// The default: asks for the same class once more.
    static let tryAgain: String = "Try Again"

    /// The alert's message, put together as the contract's
    /// `whenItCouldNotBeSaved` says (#1068, ruling 213.6): the facts, a line
    /// each.
    static func couldNotSaveMessage(shown: String, course: String, section: Int) -> String {
        var message: String = pageLabel + ": " + pageValue(course: course, section: String(section))
        message += "\n" + stillShowsLabel + ": " + shown
        message += "\n" + likelyCauseLabel + ": " + couldNotSaveCause
        return message
    }

    // MARK: - When another change reached the page at the same moment

    /// The one alert when today's class went in while another program saved
    /// the front page (#1068, page four drawing f2; ruling 127): what
    /// happened, then the facts, a line each. OK is the default; Show in
    /// Finder stands beside it only when a version was kept.
    static func anotherChangeTitle(noun: String) -> String {
        return "Another change reached the front page as today’s \(noun) was added."
    }

    static func anotherChange(class className: String) -> String {
        return "The front page now shows \(className). Open it in Obsidian to check it."
    }

    static let pageLabel: String = "Page"

    static func pageValue(course: String, section: String) -> String {
        return "Front page, \(course) Section \(section)"
    }

    static let likelyCauseLabel: String = "Likely cause"

    static let likelyCauseValue: String =
        "Obsidian, or a sync service such as iCloud Drive, saved the page at the same moment"

    static let alsoKeptLabel: String = "Also kept"

    /// `name` is the page kept beside the front page, as Obsidian names it.
    static func alsoKeptValue(kept name: String) -> String {
        return "“\(name)”, the page as the other program saved it"
    }

    /// The alert's message, put together as the contract's
    /// `whenAnotherChangeArrives` says.
    static func anotherChangeMessage(
        class className: String, course: String, section: Int, namesKept: [String]
    ) -> String {
        var message: String = anotherChange(class: className)
        message += "\n\n" + pageLabel + ": " + pageValue(course: course, section: String(section))
        message += "\n" + likelyCauseLabel + ": " + likelyCauseValue
        for name in namesKept {
            message += "\n" + alsoKeptLabel + ": " + alsoKeptValue(kept: name)
        }
        return message
    }

    /// The alert's second button (Russell's second ruling of 2026-11-20,
    /// night): the words this action has everywhere else in the app.
    static let showKept: String = "Show in Finder"

    /// What Show in Finder says instead when a kept file it was to show is
    /// no longer there (U3c review 3, LOW 2, fixed in U4a: Finder was
    /// brought forward on an unrelated window and nothing was said). One
    /// sentence per name; an informational alert with OK.
    static func keptGone(_ keptNames: [String]) -> String {
        var sentences: [String] = []
        for name in keptNames {
            sentences.append(keptGoneSentence(kept: name))
        }
        return sentences.joined(separator: " ")
    }

    static func keptGoneSentence(kept name: String) -> String {
        return "“\(name)” is no longer there, so there is nothing to show."
    }
}

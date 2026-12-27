import Foundation

/// What a teacher reads when a change moved a section's pages and the front
/// page could not follow (#1175, rulings 222.3, 223.4 and 223.5): which class it
/// still shows, why, and how to put it right. The pages stay as the change
/// left them, so this never says that nothing was changed.
/// In the contract as `class-planning.json` →
/// `sectionIndexPointer.whenItCannotFollow`.
nonisolated struct FrontPageStillShows: Equatable, Sendable {

    // MARK: - Types

    /// The words, retyped from the contract and pinned key by key
    /// (`FrontPageStillShowsTests`).
    enum Wording {

        // MARK: - Stored properties

        static let severalPublishedLocked: String = "The pages were published, but the front page is locked."
        static let severalPublishedReadOnly: String = "The pages were published, but the front page is read-only."
        static let severalPublishedAnyOther: String = "The pages were published, but the front page could not be changed."
        static let oneHiddenLocked: String = "The page was hidden, but the front page is locked."
        static let oneHiddenReadOnly: String = "The page was hidden, but the front page is read-only."
        static let oneHiddenAnyOther: String = "The page was hidden, but the front page could not be changed."
        static let severalHiddenLocked: String = "The pages were hidden, but the front page is locked."
        static let severalHiddenReadOnly: String = "The pages were hidden, but the front page is read-only."
        static let severalHiddenAnyOther: String = "The pages were hidden, but the front page could not be changed."
        static let itIsLocked: String = "It is locked."
        static let itIsReadOnly: String = "It is read-only."
        static let doneButton: String = "Done"
        static let tryAgainButton: String = "Try Again"

        /// `atDeploy.cancelButton`, in place of Done.
        static let cancelButton: String = "Cancel"

        // MARK: - Functions

        static func title(class className: String) -> String {
            return "The section’s front page still shows “\(className)”."
        }

        /// `askedAgain.nowShows`: the front page has just been changed.
        static func nowShows(class className: String) -> String {
            return "The section’s front page now shows “\(className)”."
        }

        /// `askedAgain.wouldShow`: only the front page is left to change.
        static func wouldShow(_ due: SectionIndexPointer.AnotherClassShown) -> String {
            return "The section’s front page would show “\(due.shouldShow)” instead of “\(due.shown)”."
        }

        static func onePublished(page: String, _ problem: UndoWriteProblem) -> String {
            return "“\(page)” was published, " + butTheFrontPage(problem)
        }

        static func reDated(nouns: String, _ problem: UndoWriteProblem) -> String {
            return "The \(nouns) were re-dated, " + butTheFrontPage(problem)
        }

        static func rolledOver(course: String, section: String, _ problem: UndoWriteProblem) -> String {
            return "\(course) Section \(section) was rolled over, " + butTheFrontPage(problem)
        }

        static func madeReady(course: String, section: String, _ problem: UndoWriteProblem) -> String {
            return "\(course) Section \(section) is ready for the start of the year, " + butTheFrontPage(problem)
        }

        /// How each of the four sentences above ends.
        private static func butTheFrontPage(_ problem: UndoWriteProblem) -> String {
            switch problem {
            case .locked:
                return "but the front page is locked."
            case .readOnly:
                return "but the front page is read-only."
            case .notTold:
                return "but the front page could not be changed."
            }
        }
    }

    /// The change that moved the pages.
    enum Change: Equatable, Sendable {
        /// One page, by its file's name without `.md`.
        case onePublished(page: String)
        case severalPublished
        case hidden(isSeveral: Bool)
        case reDated(noun: ClassNoun)

        /// Roll Over and Get Ready name the course as the sidebar shows it.
        case rolledOver(course: String)
        case madeReady(course: String)
    }

    /// What became of a front page that was tried again by itself.
    enum TriedAgain: Equatable, Sendable {

        /// It has just been changed, and shows this class now.
        case nowShows(String)

        /// It shows the right class already.
        case nothingToChange
        case behind(FrontPageStillShows)

        // MARK: - Computed properties

        /// What there is still to say, or nil once it is right.
        var stillBehind: FrontPageStillShows? {
            guard case .behind(let said) = self else {
                return nil
            }
            return said
        }
    }

    /// Whether the front page followed the classes hidden at Deploy (ruling
    /// 227.2).
    enum AtDeploy: Equatable, Sendable {
        case hasFollowed
        case behind(FrontPageStillShows)

        /// It could not be read before the hide nor after it, or the course
        /// is not there: which class it shows is not known.
        case cannotTell
    }

    // MARK: - Stored properties

    let change: Change

    /// The class the front page's own line names.
    let stillShows: String

    /// Whether the page itself is locked or read-only.
    var problem: UndoWriteProblem

    /// The section, for Try Again.
    let courseCode: String
    let sectionNumber: Int

    /// Whether every page was as asked already, so that the front page was
    /// all there was to change: once Try Again has changed it, that is the
    /// whole answer (ruling 227.3).
    var isAllThatWasLeft: Bool = false

    // MARK: - Computed properties

    var title: String {
        return Wording.title(class: stillShows)
    }

    /// What was done, and why the front page did not follow.
    private var whatWasDone: String {
        switch (change, problem) {
        case (.onePublished(let page), _):
            return Wording.onePublished(page: page, problem)
        case (.severalPublished, .locked):
            return Wording.severalPublishedLocked
        case (.severalPublished, .readOnly):
            return Wording.severalPublishedReadOnly
        case (.severalPublished, .notTold):
            return Wording.severalPublishedAnyOther
        case (.hidden(let isSeveral), .locked):
            return isSeveral ? Wording.severalHiddenLocked : Wording.oneHiddenLocked
        case (.hidden(let isSeveral), .readOnly):
            return isSeveral ? Wording.severalHiddenReadOnly : Wording.oneHiddenReadOnly
        case (.hidden(let isSeveral), .notTold):
            return isSeveral ? Wording.severalHiddenAnyOther : Wording.oneHiddenAnyOther
        case (.reDated(let noun), _):
            return Wording.reDated(nouns: noun.plural, problem)
        case (.rolledOver(let course), _):
            return Wording.rolledOver(course: course, section: String(sectionNumber), problem)
        case (.madeReady(let course), _):
            return Wording.madeReady(course: course, section: String(sectionNumber), problem)
        }
    }

    private var likelyCause: String {
        return "\(FrontPageWording.likelyCauseLabel): \(FrontPageWording.couldNotSaveCause)"
    }

    /// What the sheet's alert says under the title, a paragraph each.
    var paragraphsUnderTheTitle: [String] {
        switch problem {
        case .locked:
            return [whatWasDone, SaveThatStopped.Wording.frontPageLockedSteps]
        case .readOnly:
            return [whatWasDone, SaveThatStopped.Wording.frontPageReadOnlySteps]
        case .notTold:
            return [whatWasDone, likelyCause]
        }
    }

    /// The same facts for an assistant, which has no Try Again.
    var asSentences: String {
        switch problem {
        case .locked:
            return title + " " + Wording.itIsLocked + " " + SaveThatStopped.Wording.frontPageLockedStepsAskAgain
        case .readOnly:
            return title + " " + Wording.itIsReadOnly + " " + SaveThatStopped.Wording.frontPageReadOnlyStepsAskAgain
        case .notTold:
            return title + " " + likelyCause + "."
        }
    }

    // MARK: - Functions

    /// The activity trail's line, written each time this is said, to the
    /// teacher or to an assistant (ruling 222.3's own sentence).
    @MainActor
    func noteThatItIsSaid() {
        ActivityTrail.note(
            .frontPageStillShowsAnotherClass, "the section’s front page still shows “\(stillShows)”",
            course: courseCode, section: sectionNumber
        )
    }

    /// The change that published these pages, by their files' names: one
    /// page alone is named.
    static func publishing(_ pages: [String]) -> Change {
        if pages.count == 1 {
            return .onePublished(page: pages[0])
        }
        return .severalPublished
    }

    /// What to say for how the front page followed, or nil when it did, or
    /// when it shows the right class already and only its date is behind.
    @MainActor
    static func from(
        _ following: SectionIndexPointer.Following, change: Change, course: Course, sectionNumber: Int
    ) -> FrontPageStillShows? {
        guard case .refused(let problem, let shown) = following, let shown else {
            return nil
        }
        return FrontPageStillShows(
            change: change, stillShows: shown, problem: problem, courseCode: course.code, sectionNumber: sectionNumber
        )
    }
}

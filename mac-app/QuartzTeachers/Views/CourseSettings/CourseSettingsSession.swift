import Foundation
import Observation

/// What a course's settings form says and remembers beyond the settings
/// themselves, kept by the course's page so it outlives the form (#708).
///
/// The page draws the form ONLY while its Settings tab is chosen: with
/// Planning chosen the form is not in the window at all, so nothing in it can
/// hold the keyboard, be reached by Tab, or be read by VoiceOver (708 fix
/// review, H1). What the teacher typed is the course's
/// `configuration`, a model the course owns, so it was never the form's to
/// lose. What WAS the form's, as `@State`, and moved here:
///
/// - `saveNotice`: what the last change could not reach (issue #265). It stays
///   until it is no longer true, Preview Again, or leaving the course, so a look at
///   the plan must not clear it.
/// - `saveProblem`: why a change is not written; it stays until it is.
/// - `howITeachProblem`: why the How I Teach page could not be made (#329).
/// - `unitWordNotice`: what the last unit-word rename did.
/// - `putBackOffer` and `couldNotBeSaved`: the two alerts of a change that was
///   not written (#986), raised on the page (`CourseDetailContent`): a field's
///   edit can end as the form goes away.
///
/// - `chosenSection`: the section whose settings are shown (#986), so a look
///   at the plan and back keeps it.
/// - `showsAdvancedSectionSettings`: whether that group's Advanced part is
///   open, so choosing another section does not close it. It opens by itself
///   for a section with a custom domain that cannot be an address (209.4).
///
/// It starts afresh for each course: the page is rebuilt per course
/// (`.id(code)` in `MainWindowView`), and so is this.
@Observable
final class CourseSettingsSession {

    // MARK: - Types

    /// One section's custom domain for one website.
    struct MarkedDomain: Equatable {

        // MARK: - Stored properties

        let sectionNumber: Int
        let destinationType: String
    }

    // MARK: - Stored properties

    var saveNotice: SettingsSaveNotice? = nil
    var saveProblem: String? = nil
    var howITeachProblem: String? = nil
    var unitWordNotice: String? = nil

    /// A write that stopped part way and could not be finished at once: the
    /// alert offering to put it back (#899, fix round one).
    var putBackOffer: SettingPutBackOffer? = nil

    /// Whether `saveProblem` is about a change still waiting to be written,
    /// refused or failed, so Try Again is offered beside it (#986).
    var canTryAgain: Bool = false

    /// A change could not be written, twice: its alert is on screen (#986).
    var couldNotBeSaved: Bool = false

    /// What writes each finished change (#986), made when the form first
    /// asks for it.
    @ObservationIgnored private var madeAutosave: SettingsAutosave? = nil

    /// The course `madeAutosave` writes for. Reading the courses again, as
    /// every Edit > Undo does, gives the same page a new `Course`.
    @ObservationIgnored private var autosavesCourse: Course? = nil

    /// What Curriculum connections binds to (#1070), made when the page first
    /// asks for it. Here, not in the form: a change that stops is said even
    /// when Planning has been chosen meanwhile.
    @ObservationIgnored private var madeConnectionChoice: CurriculumConnectionChoice? = nil

    /// The section the "Settings for" pop-up button names; nil until the
    /// form has been shown, or when the course has no sections.
    var chosenSection: Int? = nil

    var showsAdvancedSectionSettings: Bool = false

    /// The section Advanced was last opened for, or found not to need it:
    /// asked once for each time a section is chosen, so one the teacher
    /// closed stays closed when the form is drawn again.
    @ObservationIgnored private var sectionAskedAboutAdvanced: Int? = nil

    /// The marked custom domain the banner sent the teacher to, until its box
    /// has been in view once.
    private(set) var domainToBringIntoView: MarkedDomain? = nil

    // MARK: - Functions

    /// The custom domain banner opened the page (ruling 209.4): its section is
    /// chosen, and its marked box comes into view once it is laid out.
    func openOnTheMark(ofSection sectionNumber: Int, of configuration: CourseConfiguration) {
        chosenSection = sectionNumber
        if let destinationType = configuration.firstDestinationWithAnImpossibleDomain(forSection: sectionNumber) {
            domainToBringIntoView = MarkedDomain(sectionNumber: sectionNumber, destinationType: destinationType)
        }
    }

    /// The box has been in view, or the teacher chose a section: from here on
    /// the page is never scrolled for them.
    func nothingToBringIntoView() {
        domainToBringIntoView = nil
    }

    /// The bottom row of the form, with Try Again: `sentence` until the
    /// change it is about is written.
    func offerTryAgain(_ sentence: String) {
        saveProblem = sentence
        canTryAgain = true
    }

    /// Nothing is waiting to be written: the bottom row goes.
    func nothingToTryAgain() {
        saveProblem = nil
        canTryAgain = false
    }

    /// Whether the page's changes are written to this very `Course`.
    func writesFor(_ course: Course) -> Bool {
        return autosavesCourse === course
    }

    /// The Settings page is going away: a change made just before is written
    /// (#1147).
    func thePageIsGoingAway() {
        madeAutosave?.takeAChangeNotNoticedYet()
    }

    /// The one autosave of this course's page, for both of its tabs: made
    /// anew when the page shows a course read again. The earlier one still
    /// writes, by itself, whatever it was handed.
    func autosave(for course: Course) -> SettingsAutosave {
        if let madeAutosave, writesFor(course) {
            return madeAutosave
        }
        let made: SettingsAutosave = SettingsAutosave(
            course: course,
            takingOverFrom: madeAutosave,
            write: { [weak self] (change: SettingsAutosave.Change) in
                // The page may be gone by the time its last edit is written.
                let session: CourseSettingsSession = self ?? CourseSettingsSession()
                return await CourseSettingsView(course: course, session: session).writeAFinishedChange(change)
            },
            couldNotBeWritten: { [weak self] (error: any Error) in
                self?.couldNotBeSaved = true
                self?.offerTryAgain(CourseSettingsWording.couldNotBeSavedTitle(course: course.displayCode))
                ActivityTrail.note(
                    .settingsCouldNotBeSaved,
                    "could not save the settings for " + course.code + " — tried twice — " + error.localizedDescription
                )
            },
            everythingIsKept: { [weak self] in
                // Only a sentence with Try Again beside it is about what was
                // waiting. A Put It Back that failed has its own, which the
                // next change really written takes away (`writeSettings`).
                if self?.canTryAgain == true {
                    self?.nothingToTryAgain()
                }
            }
        )
        madeAutosave = made
        autosavesCourse = course
        return made
    }

    /// The one Curriculum connections choice of this course's page: made anew
    /// when the page shows a course read again, but not while a change is
    /// being made or one that stopped is still to be answered.
    func connectionChoice(for course: Course) -> CurriculumConnectionChoice {
        if let madeConnectionChoice {
            let isOfThisCourse: Bool = madeConnectionChoice.course === course
            let isStillNeeded: Bool = madeConnectionChoice.isStillNeeded
                && madeConnectionChoice.course.hasTheSameSettingsFile(as: course)
            if isOfThisCourse || isStillNeeded {
                return madeConnectionChoice
            }
        }
        let made: CurriculumConnectionChoice = CurriculumConnectionChoice(
            course: course,
            whenSettingsAreWritten: { [weak self] in
                guard let autosave = self?.autosave(for: course) else {
                    return
                }
                // A setting changed just before may not have been noticed yet.
                autosave.takeAChangeNotNoticedYet()
                await autosave.untilEverythingIsWritten()
            }
        )
        madeConnectionChoice = made
        return made
    }

    /// Keeps the choice on a section the course has: the one chosen while it
    /// is there (adding a section never moves it), otherwise the first.
    func settleChosenSection(among sectionNumbers: [Int]) {
        let settled: Int? = sectionToShow(among: sectionNumbers)
        if chosenSection != settled {
            chosenSection = settled
        }
    }

    /// A section is shown: Advanced opens by itself when it holds a custom
    /// domain that cannot be an address, so its mark is seen (ruling 209.4;
    /// `savingSettings.customDomainAtTheEndOfAnEdit.advancedOpens`).
    func sectionIsShown(_ sectionNumber: Int, of configuration: CourseConfiguration) {
        if sectionAskedAboutAdvanced == sectionNumber {
            return
        }
        sectionAskedAboutAdvanced = sectionNumber
        if configuration.hasACustomDomainThatCannotBeAnAddress(forSection: sectionNumber) {
            showsAdvancedSectionSettings = true
        }
    }

    /// The section whose settings are shown for a course with these sections:
    /// always one of them, even before the choice has settled.
    func sectionToShow(among sectionNumbers: [Int]) -> Int? {
        if let chosenSection, sectionNumbers.contains(chosenSection) {
            return chosenSection
        }
        return sectionNumbers.first
    }
}

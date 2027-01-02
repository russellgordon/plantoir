import Foundation

/// The sentences Course Settings says in its own voice (#369, #364/#373):
/// labels and captions that used to be string literals in the view.
///
/// Every one is pinned against `contracts/shared-rules.json` →
/// `courseSettingsWording`, so the Windows app reads the same words rather
/// than retyping them, and none of them may name the machinery
/// (`userFacingLabelWords.forbidden`, CLAUDE.md rule 1).
enum CourseSettingsWording {

    // MARK: - Stored properties

    /// The locale picker's label, in Course Settings AND in the wizard, so the
    /// setting has one name wherever it is chosen. It said "Language / region
    /// (Quartz locale)" from v1.1.0 to v1.4.0: the site builder's name in a
    /// label a teacher reads (#369).
    nonisolated static let localeLabel: String = "Language and region"

    /// Under the locale picker: what the choice actually changes. The locale
    /// sets the words the website's own pages use (search, table of
    /// contents, "read time") and how dates are written — nothing else.
    nonisolated static let localeCaption: String =
        "Used for dates and the words on your website’s own pages."

    /// The colour-scheme picker's entry for a section that has no scheme
    /// chosen. It said "Quartz default (none chosen)" (#369's second site,
    /// found by the label scan).
    nonisolated static let colourSchemeNoneChosen: String = "Standard colours (none chosen)"

    /// Under the deploy folder's trail when the folder is missing, is a file
    /// or cannot be written to, and the help of a Deploy greyed for it (#986).
    nonisolated static let deployFolderGone: String =
        "Select a new folder to make it possible to deploy your site."

    /// Heads the one group of section settings (#986).
    nonisolated static let sectionSettingsHeader: String = "Section Settings"

    /// Beside the pop-up button that chooses whose settings are shown (#986).
    nonisolated static let settingsForLabel: String = "Settings for"

    // MARK: Curriculum connections (#1070): `curriculumRules.connectionForms.courseSettings`

    nonisolated static let connectionsLabel: String = "Curriculum connections"
    nonisolated static let connectionsListed: String = "Listed in full"
    nonisolated static let connectionsFolded: String = "Folded into a box"
    nonisolated static let connectionsInformation: String =
        "Each page's curriculum connection lists the expectations it addresses. "
        + "Plantoir builds the course's curriculum map from these, so the section stays on every page. "
        + "This setting changes only how it looks."

    nonisolated static func connectionsButton(_ form: CurriculumConnectionForm) -> String {
        switch form {
        case .listed:
            return connectionsListed
        case .folded:
            return connectionsFolded
        }
    }

    // MARK: My progress (#595)

    nonisolated static let myProgressHeader: String = "My progress"
    nonisolated static let myProgressInclude: String = "Include the My progress page"
    nonisolated static let myProgressHeadingsLabel: String = "Success criteria headings"

    /// Under the list while the row typed in repeats another one; {heading}
    /// is the other row's own spelling.
    nonisolated static let myProgressHeadingRepeated: String =
        "“{heading}” is already in the list. Type a different heading."

    nonisolated static func myProgressHeadingRepeated(_ heading: String) -> String {
        return myProgressHeadingRepeated.replacingOccurrences(of: "{heading}", with: heading)
    }

    /// Under a custom domain box that holds what cannot be an address.
    nonisolated static let customDomainNotPossible: String =
        "A custom domain looks like ics3u.yourschool.ca, with no spaces."

    // MARK: Printing (#454) - Course Settings' Printing section

    nonisolated static let printingHeader: String = "Printing"
    nonisolated static let printingSchoolName: String = "School name"
    nonisolated static let printingBlanks: String = "Blanks to fill in"
    nonisolated static let printingBlankName: String = "Name"
    nonisolated static let printingBlankDate: String = "Date"
    nonisolated static let printingBlankClassNumber: String = "Class #"
    /// The same in a club, whose paper prints it too (#1031, ruling 221.15).
    nonisolated static let printingBlankClassNumberForAMeeting: String = "Meeting #"
    nonisolated static let printingSchoolNameGoes: String = "School name prints"
    nonisolated static let printingCourseCodeGoes: String = "Course code prints"
    nonisolated static let printingTopLeft: String = "Top left"
    nonisolated static let printingBottomLeft: String = "Bottom left"
    nonisolated static let printingNotPrinted: String = "Not printed"
    /// How a handout labels its question pages, for the corner sketch -
    /// `printablePages.words.pageLabel`, the words the page itself prints.
    nonisolated static let printedPageLabel: String = "Page {n} of {total}"
    nonisolated static let printingCaption: String =
        "Used on pages whose settings say printable: true, when a student or you press Print."
    /// Stands for a page's own title in the sketch of the bottom-left corner,
    /// which prints the title before the course code (#499;
    /// printablePages.footer).
    nonisolated static let printingSampleTitle: String = "Page title"

    /// The row at the end of Printing: the folder where an assistant puts
    /// the materials it makes (#1257;
    /// `app-rules.json` → `configurationRules.materialsFolderRow`).
    nonisolated static let materialsFolderLabel: String = "Materials"

    nonisolated static let materialsFolderCaption: String =
        "Where an assistant puts the materials you ask it to make for this course, such as handouts and vocabulary sets."

    nonisolated static let materialsFolderGone: String =
        "Select a new folder for this course’s materials."

    /// Its drive is not connected (ruling 384).
    nonisolated static func materialsFolderDriveAway(course: String) -> String {
        return "The drive that holds this folder is not connected. "
             + "Connect it, or choose another folder, before you remove or back up \(course)."
    }

    /// An assistant recorded a folder that has the courses in it.
    nonisolated static func materialsFolderHasTheCourses(course: String) -> String {
        return "This folder has your courses in it. "
             + "Choose another folder and move the materials into it, before you remove or back up \(course)."
    }

    /// Said only if the chooser's greying is ever got round.
    nonisolated static let materialsFolderInsideACourse: String =
        "Choose a folder outside your courses. A file kept inside a course can reach the class website."

    /// The same, for the working folder or a folder it is in.
    nonisolated static let materialsFolderHoldsTheCourses: String =
        "Choose a folder that does not have your courses in it."

    /// The alert's text when a change could not be written, after a second
    /// try (#986; savingSettings.whenAChangeIsWritten).
    nonisolated static let couldNotBeSavedMessage: String =
        "Make sure your working folder is available and has free space, then try again."

    /// The sample words in every section's preview (#986), each line with the
    /// part of it drawn as a link; the second line is `sectionPreviewStart`.
    nonisolated static func sectionPreviewWelcome(noun: ClassNoun) -> String {
        return "Welcome! This is where to find today’s \(noun.singular) and everything we have done so far."
    }
    nonisolated static func sectionPreviewWelcomeLink(noun: ClassNoun) -> String {
        return "today’s \(noun.singular)"
    }
    nonisolated static let sectionPreviewSearch: String = "Search"
    nonisolated static func sectionPreviewSidebar(noun: ClassNoun) -> [String] {
        return ["All \(noun.pluralCapitalized)", "Concepts", "Tasks"]
    }

    // MARK: - Functions

    /// The sample line that names a class page, in the course's own word for
    /// a unit (Round 43 ruling 76), and the part of it drawn as a link.
    nonisolated static func sectionPreviewStart(unitWord: String) -> String {
        return "Start with \(unitWord) 2, Day 1."
    }

    nonisolated static func sectionPreviewStartLink(unitWord: String) -> String {
        return "\(unitWord) 2, Day 1"
    }

    /// That alert's title; `course` is the code as the teacher sees it.
    nonisolated static func couldNotBeSavedTitle(course: String) -> String {
        return "The settings for " + course + " couldn’t be saved."
    }

    /// The words for one print place (`CourseConfiguration.printPlaces`).
    nonisolated static func printingPlace(_ place: String) -> String {
        if place == "header_left" {
            return printingTopLeft
        }
        if place == "footer_left" {
            return printingBottomLeft
        }
        return printingNotPrinted
    }

    /// The words for one blank (`CourseConfiguration.printBlankOrder`), as
    /// the build prints them on the course's pages (scripts/print_settings.py).
    nonisolated static func printingBlank(_ blank: String, noun: ClassNoun) -> String {
        if blank == "name" {
            return printingBlankName
        }
        if blank == "date" {
            return printingBlankDate
        }
        if noun == .meeting {
            return printingBlankClassNumberForAMeeting
        }
        return printingBlankClassNumber
    }
}

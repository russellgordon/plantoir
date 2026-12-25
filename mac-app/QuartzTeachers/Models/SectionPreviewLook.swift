import Foundation

/// What one section's small preview shows (#986): the top-left corner of its
/// website, worked out from the settings the form holds now. No page is read.
/// The rule and its cases: `contracts/shared-rules.json` → `sectionPreviewLook`.
struct SectionPreviewLook: Equatable {

    // MARK: - Stored properties

    /// At the top of the website's sidebar: "📚 ICS3U S2".
    let siteTitle: String

    /// The front page's title.
    let pageTitle: String

    /// The colour scheme's light colours, as the catalogue spells them. The
    /// link colour there is the one the website wears (#1195).
    let backgroundHex: String
    let textHex: String
    let linkHex: String

    let headerFont: String
    let bodyFont: String

    /// The front page's second line and the part of it drawn as a link, with
    /// the course's own word for a unit: "Start with Module 2, Day 1."
    let startLine: String
    let startLink: String

    /// What the course calls a class: "today's meeting" in a club (#1031).
    let noun: ClassNoun

    // MARK: - Initializer

    init(configuration: CourseConfiguration, sectionNumber: Int) {
        let showsMarker: Bool = configuration.showsSectionMarker(forSection: sectionNumber)
        var title: String = configuration.emoji(forSection: sectionNumber)
        title += " " + SectionPreviewLook.headerLabel(
            courseCode: configuration.courseCode, shortName: configuration.customShortName
        )
        if showsMarker {
            title += " S\(sectionNumber)"
        }
        siteTitle = title
        noun = configuration.classNoun
        pageTitle = CourseConfiguration.landingTitle(
            courseName: configuration.shownCourseName,
            courseCode: configuration.courseCode,
            showsGrade: configuration.showsGradeInTitle(forSection: sectionNumber),
            showsSectionMarker: showsMarker,
            sectionNumber: sectionNumber
        )

        // A section with no scheme chosen is built in the standard colours.
        let chosenScheme: ColourScheme? = ColourSchemeCatalog.scheme(
            withID: configuration.colourSchemeID(forSection: sectionNumber)
        )
        let scheme: ColourScheme? = chosenScheme ?? ColourSchemeCatalog.scheme(withID: "quartz-standard")
        let colours: [String: String] = scheme?.lightModeColors ?? [:]
        backgroundHex = colours["light"] ?? "#faf8f8"
        textHex = colours["dark"] ?? "#2b2b2b"
        linkHex = colours["secondary"] ?? "#284b63"

        let fonts: FontChoice = configuration.fontChoice(forSection: sectionNumber)
        headerFont = fonts.header
        bodyFont = fonts.body
        startLine = CourseSettingsWording.sectionPreviewStart(unitWord: configuration.unitWord)
        startLink = CourseSettingsWording.sectionPreviewStartLink(unitWord: configuration.unitWord)
    }

    // MARK: - Functions

    /// The words beside the emoji, as `resolve_header_label` in
    /// `scripts/build_site.py` makes them: the code in capitals, or for a
    /// code with no grade in it, the course's own short label when it has one.
    static func headerLabel(courseCode: String, shortName: String) -> String {
        let trimmedName: String = shortName.trimmingCharacters(in: .whitespaces)
        if SectionAdder.gradeLabel(forCourseCode: courseCode).isEmpty && !trimmedName.isEmpty {
            return trimmedName
        }
        return courseCode.uppercased()
    }
}

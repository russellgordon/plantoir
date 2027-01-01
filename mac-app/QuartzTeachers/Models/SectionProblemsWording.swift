import Foundation

/// Every sentence the Problems tab, its marker and its line in the band at
/// the top of the section's page say (#717, #991).
///
/// Retyped from `contracts/shared-rules.json` → `sectionProblems.words` and
/// `sectionProblems.kinds` (each kind's label) and pinned against them key
/// by key (`SectionProblemsTests`), the arrangement `LinksChecklistWording`
/// uses. The ROWS' own words are not here: the shared Python writes them into
/// the record, worded by the folder problem's own makers.
///
/// **The parameters are Strings** so the pin can call each one with its
/// `{placeholder}` and get the contract's template back.
nonisolated enum SectionProblemsWording {

    // MARK: - The tabs

    static let tabWebsite: String = "Website"

    static let tabProblems: String = "Problems"

    // MARK: - The table

    static let columnIncluded: String = "Include"

    static let columnKind: String = "Kind"

    static let columnPage: String = "Page"

    static let columnProblem: String = "Problem"

    static let columnFirstFound: String = "First found"

    static let columnLastFound: String = "Last found"

    static let wholeSection: String = "Whole section"

    static let wholeCourse: String = "Whole course"

    static func intro(course: String, section: String) -> String {
        return "What the last preview, deploy or check of \(course) Section \(section) found. "
            + "A problem leaves this list when Plantoir no longer finds it."
    }

    static let fixedInTheSource: String = "Fixed on the page — preview or deploy this section to update it."

    // MARK: - The band

    static func bandOne(course: String, section: String) -> String {
        return "A new problem in \(course) Section \(section)."
    }

    static func bandSeveral(count: String, course: String, section: String) -> String {
        return "\(count) new problems in \(course) Section \(section)."
    }

    static let show: String = "Show"

    static let dismiss: String = "Dismiss"

    // MARK: - The marker

    static let markerHelp: String =
        "The last preview, deploy or check of this section found problems. Open its Problems tab to see them."

    // MARK: - Kinds

    /// `sectionProblems.kinds` → each kind's `label`.
    static let kindLabels: [String: String] = [
        "curriculumCoverageFoundNothing": "Curriculum map",
        "courseTeachesNothing": "Curriculum map",
        "mediaFolderMissing": "Media folder",
        "sectionIndexMissing": "Front page",
        "handWrittenCoveragePage": "Curriculum map",
        "noGradedFolders": "Curriculum map",
        "pageSettingsUnreadable": "Page settings",
        "linksIntoHiddenPages": "Link to a hidden page",
        "printPdfNotFound": "Handout",
        "figuresCouldNotBeDrawn": "Diagram, graph or plot",
        "swiftCouldNotBePrepared": "Swift program",
        "quizzesNotReady": "Self-check question",
        "runnableCodeShownAsPlainCode": "Runnable code",
        "quizzesReadDifferently": "Self-check question",
        "geogebraSketchesNotReady": "GeoGebra sketch",
        "phetSimulationsNotReady": "Science simulation",
        "musicTunesNotRight": "Music",
        "circuitsNotReady": "Circuit",
        "filesTooLargeForCloudflare": "File too large",
        "modelsNotReady": "3D model",
        "sketchNotOpenOnTheWebsite": "GeoGebra sketch",
        "sketchLineNotUnderstood": "GeoGebra sketch",
        "simulationNotStartedOnTheWebsite": "Science simulation",
        "codeNotStartedOnTheWebsite": "Runnable code",
        "diagramNotDrawnOnTheWebsite": "Diagram, graph or plot",
        "graphNotDrawnOnTheWebsite": "Diagram, graph or plot",
        "questionNotAnsweredOnTheWebsite": "Self-check question",
        "mathematicsNotShownOnTheWebsite": "Mathematics",
        "pictureMissingOnTheWebsite": "Picture",
        "videoNotLoadedOnTheWebsite": "Video",
        "modelNotOpenOnTheWebsite": "3D model",
        "tuneNotPlayedOnTheWebsite": "Music",
    ]

    /// `sectionProblems.kinds` → each kind's `scope`.
    static let kindScopes: [String: String] = [
        "curriculumCoverageFoundNothing": "section",
        "courseTeachesNothing": "section",
        "mediaFolderMissing": "course",
        "sectionIndexMissing": "section",
        "handWrittenCoveragePage": "section",
        "noGradedFolders": "section",
        "pageSettingsUnreadable": "page",
        "linksIntoHiddenPages": "page",
        "printPdfNotFound": "page",
        "figuresCouldNotBeDrawn": "page",
        "swiftCouldNotBePrepared": "page",
        "quizzesNotReady": "page",
        "runnableCodeShownAsPlainCode": "page",
        "quizzesReadDifferently": "page",
        "geogebraSketchesNotReady": "page",
        "phetSimulationsNotReady": "page",
        "musicTunesNotRight": "page",
        "circuitsNotReady": "page",
        "filesTooLargeForCloudflare": "section",
        "modelsNotReady": "page",
        "sketchNotOpenOnTheWebsite": "page",
        "sketchLineNotUnderstood": "page",
        "simulationNotStartedOnTheWebsite": "page",
        "codeNotStartedOnTheWebsite": "page",
        "diagramNotDrawnOnTheWebsite": "page",
        "graphNotDrawnOnTheWebsite": "page",
        "questionNotAnsweredOnTheWebsite": "page",
        "mathematicsNotShownOnTheWebsite": "page",
        "pictureMissingOnTheWebsite": "page",
        "videoNotLoadedOnTheWebsite": "page",
        "modelNotOpenOnTheWebsite": "page",
        "tuneNotPlayedOnTheWebsite": "page",
    ]

    // MARK: - Functions

    /// A kind's label; a kind this app does not know yet reads as its name
    /// rather than as nothing.
    static func label(ofKind kind: String) -> String {
        return kindLabels[kind] ?? kind
    }

    /// What the Page column shows for a row of `section`'s record: the
    /// section's own front page by its name (`sectionProblems.theFrontPage`,
    /// ruling 274.5), any other page by its place in the course folder.
    static func pageColumn(for row: SectionProblemRow, section: Int) -> String {
        if row.page == "section\(section)/index" {
            return SaveThatStopped.Wording.frontPage
        }
        if !row.page.isEmpty {
            return row.page
        }
        if kindScopes[row.kind] == "course" {
            return wholeCourse
        }
        return wholeSection
    }

    /// What a screen reader calls a row's tick box: the column's word, then
    /// the row's kind and page, so no two boxes sound alike (#778). `problem`
    /// is given when another row has the same kind on the same page, and is
    /// cut to 80 characters. Windows names its boxes the same. HIG,
    /// VoiceOver: "System-provided controls have generic labels by default,
    /// but you should provide more descriptive labels that convey your app's
    /// functionality."
    static func tickName(kind: String, page: String, problem: String?) -> String {
        let name: String = "\(columnIncluded): \(kind), \(page)"
        guard let problem else {
            return name
        }
        let longest: Int = 80
        if problem.count <= longest {
            return "\(name), \(problem)"
        }
        return "\(name), \(problem.prefix(longest - 1))…"
    }

    /// The band's line for this many new problems, or nil for none.
    static func bandLine(newCount: Int, course: String, section: Int) -> String? {
        if newCount < 1 {
            return nil
        }
        if newCount == 1 {
            return bandOne(course: course, section: String(section))
        }
        return bandSeveral(count: String(newCount), course: course, section: String(section))
    }
}

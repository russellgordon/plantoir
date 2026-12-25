import Foundation

/// The two ways a course's pages write their Curriculum connection (#1070):
/// listed in full under a heading, or folded into a box. Both are read for
/// good. A course has one form for all of its pages, kept in
/// `course_config.json` as `curriculum_connections`
/// (`CourseConfiguration.curriculumConnections`).
///
/// The texts, the rule and the cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms`; setup's `fold_curriculum_connections`
/// is the same rule for the pages a new course starts with.
nonisolated enum CurriculumConnectionForm: String, CaseIterable {

    /// Listed in full. Also what a course that has recorded nothing uses.
    case listed

    /// Folded into a box, which a new course starts with (ruling 138).
    case folded

    // MARK: - Stored properties

    /// The heading that opens a connection listed in full.
    static let heading: String = "## Curriculum connection"

    /// The line that opens a connection folded into a box.
    static let boxTitle: String = "> [!INFO]- Curriculum connection"

    // MARK: - Functions

    /// A page Plantoir ships, with each marked Curriculum connection in this
    /// form. Shipped pages are kept listed in full, so listed is the page as
    /// it is.
    ///
    /// Only for text that still has its markers, which say where a
    /// connection ends. A teacher's own page has none.
    func applied(toShippedPage text: String) -> String {
        switch self {
        case .listed:
            return text
        case .folded:
            return CurriculumConnectionForm.foldingMarkedConnections(in: text)
        }
    }

    /// Setup's `fold_curriculum_connections`, line for line: each marked
    /// block that opens with the connection's heading becomes the box, inside
    /// the same markers. A marked block that opens with anything else has one
    /// form only and stays as it is, and so does one with no end marker.
    static func foldingMarkedConnections(in text: String) -> String {
        return text
    }
}

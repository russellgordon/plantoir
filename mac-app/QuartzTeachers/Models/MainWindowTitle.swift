import Foundation

/// What the main window's title says (#996): the section as a teacher says
/// it, or the working folder's name when no course or section is selected.
/// `contracts/app-rules.json`, `publishedFreshness.windowTitle`.
///
/// For the title, and for the section's tab bar, whose VoiceOver name is the
/// title's (#993, D16). A sentence that names a section keeps its own name for
/// it (`SectionDetailView.sectionName`, "Deploying ICS3U-S1").
enum MainWindowTitle {

    // MARK: - Stored properties

    /// With no working folder open: the app's own name.
    static let withNoFolderOpen: String = "Plantoir"

    // MARK: - Functions

    /// "EXC2O Section 1". `courseShown` is the course's `displayCode`, so a
    /// reference course says "ICS3U" and never "ICS3U-2025".
    static func plainSection(courseShown: String, sectionNumber: Int) -> String {
        return "\(courseShown) Section \(sectionNumber)"
    }

    /// The plain title, and " — Edited" after it when there is something
    /// unpublished.
    static func section(courseShown: String, sectionNumber: Int, hasUnpublishedEdits: Bool) -> String {
        return SectionPublishState.windowTitle(
            base: plainSection(courseShown: courseShown, sectionNumber: sectionNumber),
            hasUnpublishedEdits: hasUnpublishedEdits
        )
    }

    /// The working folder's name as the Finder shows it, the same reading as
    /// the path bar's.
    static func noneSelected(workingFolder: URL?) -> String {
        guard let workingFolder else {
            return withNoFolderOpen
        }
        return FileManager.default.displayName(atPath: workingFolder.path)
    }
}

import Foundation

/// What the dialog after a restore that could not find some pictures shows
/// (#785 pm-3): the pictures, one row each, by their folder inside Media and
/// their name, and the kept-files paragraph when the restore also kept
/// files. No sentence names a picture; the rows do.
struct PicturesMissingReport: Identifiable, Equatable {

    // MARK: - Stored properties

    let id: UUID = UUID()

    /// Each missing picture's folder inside Media and its name
    /// ("unit 2/graph.png"), in the order the restore handed them back.
    let pictures: [String]

    /// The kept sentences (`WholeCourseRestore.sentenceForWhatWasKept`), or
    /// nil when the restore kept nothing.
    let keptFiles: String?

    // MARK: - Computed properties

    var title: String {
        return ""
    }

    var message: String {
        return ""
    }

    /// What Copy List puts on the clipboard.
    var listToCopy: String {
        return ""
    }

    // MARK: - Initializer

    /// `picturesInTheCourse` as `RestoreSwap.Restored.picturesNotPutBack`
    /// holds them, inside the course (`Media/...`).
    init(picturesInTheCourse: [String], keptFiles: String?) {
        self.pictures = []
        self.keptFiles = keptFiles
    }
}

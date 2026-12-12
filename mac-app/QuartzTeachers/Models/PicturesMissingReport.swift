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
        return RestoreWholeCourseWording.picturesMissingTitle
    }

    var message: String {
        return RestoreWholeCourseWording.picturesMissing
    }

    /// The table's rows, each with its place in the list as its identity.
    var rows: [Row] {
        var rows: [Row] = []
        var index: Int = 0
        for picture in pictures {
            rows.append(Row(id: index, picture: picture))
            index = index + 1
        }
        return rows
    }

    /// What Copy List puts on the clipboard: every row, one per line, in the
    /// table's order (Russell's round 6: "it copies every line of missing
    /// files all at once").
    var listToCopy: String {
        var lines: String = ""
        for picture in pictures {
            if !lines.isEmpty {
                lines += "\n"
            }
            lines += picture
        }
        return lines
    }

    // MARK: - Initializer

    /// `picturesInTheCourse` as `RestoreSwap.Restored.picturesNotPutBack`
    /// holds them, inside the course (`Media/...`).
    init(picturesInTheCourse: [String], keptFiles: String?) {
        var pictures: [String] = []
        for pictureInTheCourse in picturesInTheCourse {
            pictures.append(RestoreWholeCourseWording.pathInsideMedia(pictureInTheCourse))
        }
        self.pictures = pictures
        self.keptFiles = keptFiles
    }

    // MARK: - Functions

    /// The dialog a restore that worked shows, or nil when it found every
    /// picture. The kept-files paragraph is `sentenceForWhatWasKept`'s.
    static func after(_ restored: RestoreSwap.Restored, courseCode: String) -> PicturesMissingReport? {
        if restored.picturesNotPutBack.isEmpty {
            return nil
        }
        return PicturesMissingReport(
            picturesInTheCourse: restored.picturesNotPutBack,
            keptFiles: WholeCourseRestore.sentenceForWhatWasKept(restored, courseCode: courseCode)
        )
    }

    // MARK: - Row

    /// One row of the table: a picture's folder inside Media and its name.
    struct Row: Identifiable {

        // MARK: - Stored properties

        let id: Int
        let picture: String
    }
}

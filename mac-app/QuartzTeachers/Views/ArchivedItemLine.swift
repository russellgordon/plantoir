import SwiftUI

/// The line under the name on an archive's page. Usually it says that the
/// archive is not part of the courses; when the archive holds materials that
/// a restore of it would not bring back, because the folder for them is there
/// and is kept, it says how to get them (#1257, ruling 384;
/// `contracts/course-management.json` → `backups.materials.restoreFromArchived`).
struct ArchivedItemLine: View {

    // MARK: - Types

    /// What the comparison depends on. It is made again when this changes.
    struct Asked: Equatable {

        // MARK: - Stored properties

        let archive: URL
        let courseThere: URL?

        /// How often a window has come to the front: the teacher may have
        /// renamed the folder in the Finder.
        let looks: Int
    }

    // MARK: - Stored properties

    let item: ArchivedItem

    /// The folder of the course a restore would move to Archived first, unless
    /// the archive is of one kept for reference, which the look finds.
    let courseThere: URL?

    let usualLine: String

    /// The folder that is there and would be kept, once that is known.
    @State private var folderKept: URL?

    @State private var looks: Int = 0

    // MARK: - Body

    var body: some View {
        Text(line)
            .task(id: Asked(archive: item.fileURL, courseThere: courseThere, looks: looks)) {
                await lookAgain()
            }
            .modifier(LooksAgainAtDeployFolders {
                looks += 1
            })
    }

    // MARK: - Computed properties

    var line: String {
        if courseThere != nil, let folderKept {
            return RestoreWholeCourseWording.archiveHoldsOtherMaterials(folder: folderKept.lastPathComponent)
        }
        return usualLine
    }

    // MARK: - Functions

    private func lookAgain() async {
        var found: URL? = nil
        if let courseThere {
            found = await MaterialsComingBack.folderKept(
                byRestoring: item, over: courseThere
            )
        }
        // Another archive was selected meanwhile: the next look answers.
        if !Task.isCancelled && found != folderKept {
            folderKept = found
        }
    }
}

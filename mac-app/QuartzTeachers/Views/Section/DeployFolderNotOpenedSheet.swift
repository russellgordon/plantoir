import SwiftUI

/// The sheet over a section whose deploy stopped at a folder Plantoir could
/// not open (#870, ruling 209.23): what happened, what to do, and the way to
/// the folder.
struct DeployFolderNotOpenedSheet: View {

    // MARK: - Stored properties

    let found: DeployFolderNotOpened

    /// The course as its teacher knows it, and where its folder is.
    let courseName: String
    let courseDirectory: URL

    @Environment(\.dismiss) var dismiss

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(found.reason)
                .accessibilityIdentifier("folderNotOpenedReason")
            Text(DeployFolderNotOpened.advice)
                .accessibilityIdentifier("folderNotOpenedAdvice")
            HStack {
                Spacer()
                // The sheet stays open: its second paragraph is what to do
                // once the Finder shows the folder.
                Button(DeployFolderNotOpened.showInFinder) {
                    FolderActions.showInFinder([found.folderURL(inCourseAt: courseDirectory)])
                }
                .accessibilityIdentifier("folderNotOpenedShowInFinder")
                Button(DeployFolderNotOpened.done) {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
                .accessibilityIdentifier("folderNotOpenedDone")
            }
            .padding(.top, 8)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(
            DeployFolderNotOpened.title(course: courseName, section: String(found.section)),
            identifier: "folderNotOpenedTitle"
        )
        .frame(width: 460)
    }
}

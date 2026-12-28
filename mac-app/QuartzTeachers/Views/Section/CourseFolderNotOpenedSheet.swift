import SwiftUI

/// The sheet over a section whose deploy or preview stopped at a folder
/// Plantoir could not open (#870, rulings 209.23 and 211.4): what happened, what to do, and the way to
/// the folder.
struct CourseFolderNotOpenedSheet: View {

    // MARK: - Stored properties

    let found: CourseFolderNotOpened

    /// The course as its teacher knows it, and where its folder is.
    let courseName: String
    let courseDirectory: URL

    @Environment(\.dismiss) var dismiss

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(found.reason)
                .accessibilityIdentifier("folderNotOpenedReason")
            Text(found.advice)
                .accessibilityIdentifier("folderNotOpenedAdvice")
            HStack {
                DialogHelpButton(.deployFailed)
                Spacer()
                // The sheet stays open: its second paragraph is what to do
                // once the Finder shows the folder.
                Button(CourseFolderNotOpened.showInFinder) {
                    FolderActions.showInFinder([found.folderURL(inCourseAt: courseDirectory)])
                }
                .accessibilityIdentifier("folderNotOpenedShowInFinder")
                Button(CourseFolderNotOpened.done) {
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
            found.title(course: courseName, section: String(found.section)),
            identifier: "folderNotOpenedTitle"
        )
        .frame(width: 460)
    }
}

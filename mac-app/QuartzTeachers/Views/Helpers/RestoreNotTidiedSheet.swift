import SwiftUI

/// The sheet for a Restore that did not happen because what an earlier one
/// left could not be tidied up (#1163, ruling 211.22): the system's own alert
/// on the window, with Done and Try Again. Try Again, the default, presses the
/// same Restore again.
struct RestoreNotTidiedSheet: ViewModifier {

    // MARK: - Stored properties

    let workspace: WorkspaceModel

    // MARK: - Computed properties

    private var isShown: Binding<Bool> {
        return Binding<Bool>(
            get: { () -> Bool in
                return workspace.restoreNotTidied != nil
            },
            set: { (shown: Bool) in
                if !shown {
                    workspace.restoreNotTidied = nil
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content.alert(
            RestoreWholeCourseWording.earlierRestoreNotTidiedTitle(course: workspace.restoreNotTidied?.courseCode ?? ""),
            isPresented: isShown,
            presenting: workspace.restoreNotTidied
        ) { (notTidied: WorkspaceModel.RestoreNotTidied) in
            Button(RestoreWholeCourseWording.tryAgainButton) {
                // Carried in the button, since the closing clears the model.
                workspace.restoreNotTidied = notTidied
                workspace.tryTheRestoreAgain()
            }
            .keyboardShortcut(.defaultAction)
            Button(RestoreWholeCourseWording.doneButton, role: .cancel) {
                workspace.restoreNotTidied = nil
            }
            .keyboardShortcut(.cancelAction)
        } message: { (notTidied: WorkspaceModel.RestoreNotTidied) in
            Text(RestoreWholeCourseWording.earlierRestoreNotTidied(course: notTidied.courseCode))
        }
        .alertLook(.earlierRestoreNotTidied)
    }
}

import SwiftUI

/// The sheets and alerts for the groups on the Reference Courses shelf
/// (#572, third piece): New Group…, Rename Group…, and a change that did not
/// happen. Remove Group and Start the Groups Again ask nothing (#1002).
/// On a view of its own, beside the sidebar's other presenters, so the
/// sidebar's chain of modifiers stays one the compiler can read.
///
/// It also listens for a change any window on this folder made, so this
/// window's shelf is drawn from the file as it is now.
struct ReferenceGroupPresenter: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Computed properties

    var isMakingAGroup: Binding<Bool> {
        return Binding(
            get: { return workspace.isMakingAReferenceGroup },
            set: { showing in
                if !showing {
                    workspace.isMakingAReferenceGroup = false
                    workspace.newGroupThenMove = nil
                }
            }
        )
    }

    var renameRequest: Binding<ReferenceShelfGroup?> {
        return Binding(
            get: { return workspace.renameGroupRequest },
            set: { request in
                workspace.renameGroupRequest = request
            }
        )
    }

    var isShowingAProblem: Binding<Bool> {
        return Binding(
            get: { return workspace.referenceGroupProblem != nil },
            set: { showing in
                if !showing {
                    workspace.referenceGroupProblem = nil
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .sheet(isPresented: isMakingAGroup) {
                ReferenceGroupNameSheet(purpose: .make)
            }
            .sheet(item: renameRequest) { group in
                ReferenceGroupNameSheet(purpose: .rename(group))
            }
            .alert(workspace.referenceGroupProblem?.title ?? "", isPresented: isShowingAProblem) {
                Button("OK") {
                    workspace.referenceGroupProblem = nil
                }
            } message: {
                Text(workspace.referenceGroupProblem?.sentence ?? "")
            }
            .alertLook(.referenceGroupsNotChanged)
            // What is open in Obsidian changes only while Obsidian is used,
            // so it is read again whenever Plantoir comes back to the front.
            .onAppear {
                workspace.readWhatIsOpenInObsidian()
            }
            .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
                workspace.readWhatIsOpenInObsidian()
            }
            .onReceive(NotificationCenter.default.publisher(for: ReferenceShelfStore.didChange)) { notification in
                if let path = notification.object as? String, path == workspace.coursesDirectoryURL?.path {
                    workspace.refreshReferenceShelf()
                }
            }
    }
}

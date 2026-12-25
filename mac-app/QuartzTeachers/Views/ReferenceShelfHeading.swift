import SwiftUI

/// The "Reference Courses" heading in the sidebar (#572, #834): its title,
/// its right-click menu, and since #834 a small button that opens the SAME
/// menu (Russell, 2026-11-13), so a teacher who never right-clicks finds New
/// Reference Course…, New Group… and, while the arrangement cannot be read,
/// Start the Groups Again. The right-click and the Course menu stay.
///
/// One list of items, `ReferenceShelfHeadingMenu`, is drawn by both, so the
/// button can never offer something the right-click does not.
///
/// The button is a borderless menu button, the sidebar's own control style
/// (the footer's + and − are `.borderless`): AppKit draws its hover and its
/// pressed state, Tab reaches it with keyboard navigation on, and VoiceOver
/// names it `headingMenuLabel`. It is never disabled: New Reference
/// Course… applies whenever the shelf is drawn, so there is always
/// something it can do, and the shelf heading is drawn only when the shelf
/// holds a course or a group.
struct ReferenceShelfHeading: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Body

    var body: some View {
        HStack(spacing: 4) {
            Text(ReferenceWording.groupTitle)
            Spacer(minLength: 0)
            Menu {
                ReferenceShelfHeadingMenu(isTheRightClickMenu: false)
            } label: {
                Label(ReferenceGroupWording.headingMenuLabel, systemImage: "ellipsis.circle")
                    .labelStyle(.iconOnly)
            }
            .menuStyle(.borderlessButton)
            .menuIndicator(.hidden)
            .fixedSize()
            .help(ReferenceGroupWording.headingMenuLabel)
            .accessibilityLabel(ReferenceGroupWording.headingMenuLabel)
            .accessibilityIdentifier("referenceShelfHeadingMenu")
        }
        .contextMenu {
            ReferenceShelfHeadingMenu(isTheRightClickMenu: true)
        }
    }
}

/// What the Reference Courses heading offers, by right-click and by its
/// button alike (#834). While the groups cannot change, the button's menu dims
/// New Group… and the right-click menu leaves it out (#1014), as the HIG asks
/// of each kind of menu.
struct ReferenceShelfHeadingMenu: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    let isTheRightClickMenu: Bool

    // MARK: - Body

    var body: some View {
        // The shelf's own door to the New Course wizard (#572), opening it
        // with the reference choice already made. The shelf is drawn only
        // when it holds a course or a group, so the wizard's own toggle is
        // the door for a teacher with neither.
        // Dimmed or left out while the folder's drive is not connected, as
        // New Group… is (#1068, ruling 225.5).
        if !workspace.folderIsAway || !isTheRightClickMenu {
            Button(ReferenceCreationWording.newReferenceCourseMenuItem, systemImage: "plus") {
                workspace.whenTheFolderIsThere {
                    workspace.newCourseWizardIsForReference = true
                    workspace.isShowingNewCourseWizard = true
                }
            }
            .disabled(workspace.folderIsAway)
            .accessibilityIdentifier("newReferenceCourse")
        }
        if workspace.referenceGroupsMayChange || !isTheRightClickMenu {
            Button(ReferenceGroupWording.newGroupMenuItem, systemImage: "folder.badge.plus") {
                workspace.whenTheFolderIsThere {
                    workspace.newGroupThenMove = nil
                    workspace.isMakingAReferenceGroup = true
                }
            }
            .disabled(!workspace.referenceGroupsMayChange)
            .accessibilityIdentifier("newReferenceGroup")
        }
        // An arrangement that cannot be read is not a dead end: the way out
        // is here, said in a sentence by the button's menu; the right-click
        // menu gives no reasons (#1014). A newer version's arrangement is
        // left as it is.
        if let refusal = workspace.referenceShelf.refusal, !workspace.folderIsAway {
            if !isTheRightClickMenu || workspace.referenceShelf.mayStartAgain {
                Divider()
            }
            if !isTheRightClickMenu {
                Text(refusal)
            }
            if workspace.referenceShelf.mayStartAgain {
                Button(ReferenceGroupWording.startAgainMenuItem) {
                    workspace.whenTheFolderIsThere {
                        workspace.startReferenceGroupsAgain()
                    }
                }
                .accessibilityIdentifier("startReferenceGroupsAgain")
            }
        }
    }
}

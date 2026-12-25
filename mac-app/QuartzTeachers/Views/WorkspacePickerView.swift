import SwiftUI

/// Shown until a valid working folder has been chosen: explains what the
/// app needs and offers the folder picker.
struct WorkspacePickerView: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Body

    var body: some View {
        VStack(spacing: 16) {
            // Once a folder HAS been chosen and is awaiting confirmation,
            // a headline saying "Choose Your Working Folder" answers a
            // question that was just answered — so the header appears only
            // while choosing, and the confirmation stands on its own. The
            // same goes for a synced folder awaiting the teacher's decision.
            if !workspace.workspaceCanBeInitialized && !workspace.needsCloudSyncDecision {
                Image(systemName: "folder.badge.gearshape")
                    .font(.system(size: 56))
                    .foregroundStyle(.secondary)

                Text("Choose Your Working Folder")
                    .font(.title2)
                    .bold()

                Text("Pick the folder where your course notes live — the one with your courses inside (for example, “Course Notes” on your Desktop). Starting from scratch? Choose an empty folder instead.")
                    .frame(maxWidth: 460)
                    .multilineTextAlignment(.center)
                    .foregroundStyle(.secondary)
            }

            if let problem = workspace.workspaceProblem {
                StatusColour.blocking.sentence(problem)
                    .frame(maxWidth: 460)
                    .multilineTextAlignment(.center)
            }

            // Why the folder this window was about to open is not open: a
            // remembered one that could not be reopened (#311), or a chosen
            // one the website builder cannot reach (#290). Never red — it
            // describes where a folder is, not a mistake.
            if let notOpened = workspace.folderNotOpened, !notOpened.isShownAsAlert {
                VStack(spacing: 10) {
                    if notOpened.showsPathBar {
                        WorkspacePickerView.chosenFolderPathBar(for: URL(fileURLWithPath: notOpened.folderPath))
                    }
                    if let headline = notOpened.headline {
                        Text(headline)
                            .bold()
                            .multilineTextAlignment(.center)
                    }
                    Text(notOpened.detail)
                        .multilineTextAlignment(.center)
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: 520)
                .accessibilityIdentifier("folderNotOpened")
            }

            // The folder under discussion, named FIRST — before the
            // empty-folder offer, and before the note about syncing, both
            // of which are about it.
            if let chosenURL = workspace.workspaceURL, workspace.workspaceCanBeInitialized || workspace.needsCloudSyncDecision {
                // No `ViewThatFits` wrapper here any more: the bar itself
                // now prefers its natural size, collapses the ancestors to
                // icons when the path is too long for the space, and only
                // scrolls when even that does not fit — the first of which
                // is what this stack used to arrange for itself. It moved into FinderPathBarView on 2026-09-09
                // because the WINDOW's bar had the same need and did not
                // have the same workaround (issue #145).
                WorkspacePickerView.chosenFolderPathBar(for: chosenURL)
            }

            // A folder a cloud service keeps in sync: say so here, where the
            // teacher can still change their mind for free. Shown above the
            // empty-folder offer too, so setting up a synced folder is done
            // knowing what it costs. Never red — this is not a mistake, it
            // is a choice.
            if let syncedFolder = workspace.syncedFolder, workspace.needsCloudSyncDecision {
                VStack(alignment: .leading, spacing: 10) {
                    Text(CloudSyncWording.headline(service: syncedFolder.serviceName))
                        .bold()
                    CloudSyncExplanationView(syncedFolder: syncedFolder)
                }
                .frame(maxWidth: 520, alignment: .leading)
                .accessibilityIdentifier("cloudSyncChoice")
            }

            if workspace.workspaceCanBeInitialized {
                Text("This folder is empty. Set it up as your new working folder? Everything needed will be added for you, and you can create your first course right away.")
                    .frame(maxWidth: 460)
                    .multilineTextAlignment(.center)

                // While the setting up runs, the button SAYS so and both
                // buttons go quiet. What it is doing takes a couple of
                // seconds on a fast disk and much longer on a slow one —
                // see `WorkspaceModel.isInitializingWorkspace` — and a
                // button that stays pressable under a frozen window is how
                // ordinary work comes to look like a hang.
                Button {
                    workspace.whenTheFolderIsThere {
                        Task {
                            await workspace.initializeWorkspaceInBackground()
                        }
                    }
                } label: {
                    if workspace.isInitializingWorkspace {
                        HStack(spacing: 8) {
                            ProgressView()
                                .controlSize(.small)
                            Text("Setting Up…")
                        }
                    } else {
                        Text("Set Up This Folder")
                    }
                }
                // Return sets the folder up — except while the note about
                // a synced folder is showing, when going ahead is a
                // decision and a Return pressed out of habit must not make
                // it. Grey, not dim blue, while it cannot be pressed
                // (#457, the HIG sweep), nor while the folder's drive is not
                // connected (#1068).
                .defaultButton(
                    isEnabled: !workspace.isInitializingWorkspace && !workspace.folderIsAway,
                    isTheDefault: !workspace.needsCloudSyncDecision
                )
                .accessibilityIdentifier("initializeFolderButton")

                Button(CloudSyncWording.chooseDifferentFolderButton) {
                    workspace.isChoosingWorkspace = true
                }
                .disabled(workspace.isInitializingWorkspace)
                .accessibilityIdentifier("chooseFolderButton")
            } else if workspace.needsCloudSyncDecision {
                // An existing working folder that is synced: going ahead is
                // one press, and so is picking another. Neither is the
                // default action — a Return pressed out of habit should not
                // decide this.
                Button(CloudSyncWording.useAnywayButton) {
                    workspace.acknowledgeCloudSync()
                }
                .buttonStyle(.borderedProminent)
                .accessibilityIdentifier("useSyncedFolderButton")

                Button(CloudSyncWording.chooseDifferentFolderButton) {
                    workspace.isChoosingWorkspace = true
                }
                .accessibilityIdentifier("chooseFolderButton")
            } else {
                Button("Choose Folder…") {
                    workspace.isChoosingWorkspace = true
                }
                .keyboardShortcut(.defaultAction)
                .accessibilityIdentifier("chooseFolderButton")
            }
        }
        .padding(40)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    // MARK: - Functions

    /// The path bar under the folder a teacher has just chosen, exactly as
    /// the confirmation screen draws it.
    ///
    /// A function of its own so that `PathBarWidthTests` measures what this
    /// screen draws rather than a copy of it — which holds only while `body`
    /// calls this and adds nothing after it, so keep it that way.
    ///
    /// It has NO width limit of its own, on purpose (issue #295). Until
    /// 2026-09-25 it carried `.frame(maxWidth: 520)`, added on 2026-08-09 when
    /// the bar was a scroll view that filled any width it was offered and so
    /// needed holding in. Since issues #145 and #148 the bar asks only for
    /// the room its crumbs need and hides the folders' names only when they
    /// do not fit — but the 520 still decided "do not fit", whatever the
    /// window's width. An ordinary Desktop path needs about 554 points, so it
    /// lost every name except the folder's own at every window size. The
    /// window is at least 900 wide and the screen is padded by 40 each side,
    /// so the bar is now offered at least 820.
    static func chosenFolderPathBar(for folderURL: URL) -> some View {
        FinderPathBarView(folderURL: folderURL)
    }
}

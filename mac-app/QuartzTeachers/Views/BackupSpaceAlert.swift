import SwiftUI

/// The one alert about the space backups use (#1063, R43-92): shown once
/// ever, over the window of the folder whose backups came close to the
/// limit. Open Settings… opens the Backups pane.
struct BackupSpaceAlert: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    @Environment(\.openSettings) var openSettings

    // MARK: - Computed properties

    private var isPresented: Binding<Bool> {
        return Binding(
            get: {
                return workspace.backupSpaceNotice != nil && !AppSettings.shared.hasBeenToldAboutBackupSpace
            },
            set: { isShown in
                if !isShown && workspace.backupSpaceNotice != nil {
                    workspace.backupSpaceNotice = nil
                    AppSettings.shared.hasBeenToldAboutBackupSpace = true
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert(
                BackupSpaceWording.alertTitle,
                isPresented: isPresented,
                presenting: workspace.backupSpaceNotice
            ) { _ in
                Button(BackupSpaceWording.openSettingsButton) {
                    SettingsPane.select(.backups)
                    openSettings()
                }
                .keyboardShortcut(.defaultAction)
                Button(BackupSpaceWording.notNowButton, role: .cancel) {}
                    .keyboardShortcut(.cancelAction)
            } message: { notice in
                Text(BackupSpaceWording.alertMessage(inUse: notice.inUse, limit: notice.limit))
            }
            .alertLook(.backupsCloseToTheirLimit)
    }
}

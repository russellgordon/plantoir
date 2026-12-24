import AppKit
import SwiftUI

/// Plantoir ▸ Settings ▸ Backups (#1063, R43-80 and R43-92): what the
/// backups of the working folder in front use, and how much they may.
///
/// The one place the space backups use is shown. With more than one working
/// folder open, the front one's name is above the line.
struct BackupsSettingsView: View {

    // MARK: - Types

    /// The working folder in front, as the pane shows it.
    struct FrontFolder: Equatable {

        // MARK: - Stored properties

        let coursesDirectoryURL: URL

        /// Its name, or nil when it is the only folder open.
        let name: String?

        /// Its backups' names, so the pane counts again when they change.
        let backupIDs: [String]
    }

    // MARK: - Stored properties

    @State var settings: AppSettings = AppSettings.shared

    @State var frontFolder: FrontFolder?

    /// What that folder's backups use, or nil until they are measured.
    @State var entries: [BackupSpace.Entry]?

    // MARK: - Computed properties

    var body: some View {
        Form {
            Section {
                VStack(alignment: .leading, spacing: 6) {
                    Picker(usesLabel, selection: chosenLimit) {
                        ForEach(BackupSpaceLimit.allCases) { limit in
                            Text(limit.title).tag(limit)
                        }
                    }
                    .pickerStyle(.menu)
                    .accessibilityIdentifier("backupSpaceLimitPicker")
                    if let overTheLimit {
                        StatusColour.warning.sentence(overTheLimit)
                            .font(.callout)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("backupsOverTheLimit")
                    }
                }
                HStack {
                    Spacer()
                    // It opens All Backups in the main window, so it takes an
                    // ellipsis (HIG, Buttons: "when a push button opens
                    // another window, view, or app").
                    Button(BackupSpaceWording.showAllBackupsButton) {
                        BackupsSettingsView.showAllBackups(in: UndoMenuState.frontmostWindowModel())
                    }
                    .disabled(!BackupsSettingsView.canShowAllBackups(of: frontFolder))
                    .accessibilityIdentifier("showAllBackupsButton")
                }
            } header: {
                if let name = frontFolder?.name {
                    Text(name)
                }
            }
        }
        .formStyle(.grouped)
        .onAppear {
            followTheFrontFolder()
        }
        .onReceive(NotificationCenter.default.publisher(for: NSWindow.didBecomeMainNotification)) { _ in
            followTheFrontFolder()
        }
        .onReceive(NotificationCenter.default.publisher(for: NSWindow.didBecomeKeyNotification)) { _ in
            followTheFrontFolder()
        }
        .onChange(of: BackupsSettingsView.backupIDsOfEveryWindow()) {
            followTheFrontFolder()
        }
        .task(id: frontFolder) {
            await measure()
        }
        // `.contain` BEFORE the identifier (#353): without it SwiftUI puts
        // the container's identifier on every element inside it.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("backupsSettings")
    }

    /// The menu's choice. The trail line is written here, so an Undo of the
    /// choice, which is not a choice in this menu, writes none.
    private var chosenLimit: Binding<BackupSpaceLimit> {
        return Binding(
            get: {
                return settings.backupSpaceLimit
            },
            set: { limit in
                BackupsSettingsView.choose(limit, in: settings)
            }
        )
    }

    /// "Backups use 640 MB", or the pane's own name while there is no
    /// folder to count or the count is not in yet.
    private var usesLabel: String {
        guard let entries else {
            return BackupSpaceWording.paneTitle
        }
        return BackupSpaceWording.uses(BackupSpace.inUse(entries))
    }

    private var overTheLimit: String? {
        return BackupsSettingsView.overTheLimit(entries: entries ?? [], limit: settings.backupSpaceLimit)
    }

    // MARK: - Functions

    /// The teacher chose `limit` in the menu.
    static func choose(_ limit: BackupSpaceLimit, in settings: AppSettings) {
        if limit == settings.backupSpaceLimit {
            return
        }
        settings.backupSpaceLimit = limit
        ActivityTrail.note(.backupSpaceLimitChosen, limitChangedWords)
    }

    /// The trail's words for a new choice: never a size.
    static let limitChangedWords: String = "Settings ▸ Backups — changed how much space backups may use"

    /// The line under the menu, only while the teacher's own backups alone
    /// pass the limit.
    static func overTheLimit(entries: [BackupSpace.Entry], limit: BackupSpaceLimit) -> String? {
        let teachersOwn: Int64 = BackupSpace.inUseByTheTeachersOwn(entries)
        guard let limitBytes = limit.bytes, teachersOwn > limitBytes else {
            return nil
        }
        return BackupSpaceWording.overTheLimit(teachersOwn: teachersOwn)
    }

    /// The folder to count: `front`'s, named only when `models` have more
    /// than one working folder open between them.
    static func frontFolder(front: WorkspaceModel?, among models: [WorkspaceModel]) -> FrontFolder? {
        guard let coursesDirectoryURL = front?.coursesDirectoryURL else {
            return nil
        }
        var openFolders: Set<String> = []
        for model in models {
            if let theirs = model.coursesDirectoryURL {
                openFolders.insert(BackupSpace.comparablePath(theirs))
            }
        }
        var name: String?
        if openFolders.count > 1 {
            name = coursesDirectoryURL.deletingLastPathComponent().lastPathComponent
        }
        var backupIDs: [String] = []
        for item in front?.backupItems ?? [] {
            backupIDs.append(item.id)
        }
        return FrontFolder(coursesDirectoryURL: coursesDirectoryURL, name: name, backupIDs: backupIDs)
    }

    /// Whether there is an All Backups to show: with no folder open, or no
    /// backups in it, the sidebar has no such row, and the button is grey.
    static func canShowAllBackups(of folder: FrontFolder?) -> Bool {
        guard let folder else {
            return false
        }
        return !folder.backupIDs.isEmpty
    }

    /// Brings the folder's window to the front with All Backups selected.
    /// Settings stays open.
    static func showAllBackups(in model: WorkspaceModel?) {
        guard let model else {
            return
        }
        model.isShowingBackups = true
        model.selection = .allBackups
        model.window?.makeKeyAndOrderFront(nil)
    }

    private static func backupIDsOfEveryWindow() -> [String] {
        var ids: [String] = []
        for model in WorkspaceModel.windowModels {
            for item in model.backupItems {
                ids.append(item.id)
            }
        }
        return ids
    }

    private func followTheFrontFolder() {
        let found: FrontFolder? = BackupsSettingsView.frontFolder(
            front: UndoMenuState.frontmostWindowModel(), among: WorkspaceModel.windowModels
        )
        if found?.coursesDirectoryURL != frontFolder?.coursesDirectoryURL {
            entries = nil
        }
        frontFolder = found
    }

    private func measure() async {
        guard let frontFolder else {
            return
        }
        let measured: [BackupSpace.Entry] = await BackupSpace.measured(
            inCoursesDirectory: frontFolder.coursesDirectoryURL
        )
        if !Task.isCancelled {
            entries = measured
        }
    }
}

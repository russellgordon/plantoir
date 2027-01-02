import AppKit
import SwiftUI

/// One window's worth of app: its own working folder, remembered separately
/// from every other window's.
///
/// macOS restores the windows and their frames; the folders come from the
/// app's own list, keyed by frame. SwiftUI's per-window persistence is
/// deliberately not involved: both `@SceneStorage` and presented values
/// proved to share one value across the group's windows on restore — last
/// writer wins — which put every window on the same folder.
struct WindowRootView: View {

    // MARK: - Stored properties

    /// This window's own model. Each window has one. Created bare: the
    /// window-group closure runs on every render, so anything decided in
    /// an initializer here runs at the wrong moments — the folder is
    /// decided in onAppear instead, on the actual new window.
    @State var workspace: WorkspaceModel = WorkspaceModel()

    /// This window's claim on the remembered folders.
    @State var claimant: WindowFolderClaimant = WindowFolderClaimant()

    /// Identifies this window in the log, so two windows can be told apart.
    @State var windowIdentity: String = String(UUID().uuidString.prefix(4))

    /// Handed to `SectionFromNotification`, which opens a new window when a
    /// clicked notification's folder is open in none (#306).
    @Environment(\.openWindow) var openWindow

    // MARK: - Body

    var body: some View {
        MainWindowView()
            .environment(workspace)
            .focusedSceneValue(\.workspace, workspace)
            .modifier(EscapeClosesTheTip(workspace: workspace))
            .onAppear {
                WorkspaceModel.registerWindowModel(workspace)
                // Every window installs it; any live one opens the next.
                SectionFromNotification.openMainWindow = {
                    openWindow(id: "main")
                }
                // Before the first frame commits, so the picker never shows
                // on the way in: the window decides its folder here — the
                // last working folder when it is on its own, the key
                // window's beside others (`WindowStartRule`). A window that
                // may yet claim a remembered one holds quietly instead, and
                // decides when the claim below resolves.
                workspace.adoptFolderForNewWindow()
            }
            .background(WindowAccessor { window in
                workspace.window = window
                TipsModel.shared.askSoon()
                attemptClaim(for: window)
                let folderPath: String = LogRedactor.redacting(workspace.workspaceURL?.path ?? "")
                AppLog.interface.info("""
                    window \(windowIdentity, privacy: .public) opened in \
                    "\(folderPath, privacy: .public)" \
                    at \(NSStringFromRect(window.frame), privacy: .public)
                    """)
                WorkspaceModel.rememberOpenFolders()
            })
            .onChange(of: workspace.workspaceURL) {
                let folderPath: String = LogRedactor.redacting(workspace.workspaceURL?.path ?? "")
                AppLog.interface.info("""
                    window \(windowIdentity, privacy: .public) moved to \
                    "\(folderPath, privacy: .public)"
                    """)
                WorkspaceModel.rememberOpenFolders()
                if workspace.window?.isKeyWindow == true, let path = workspace.workspaceURL?.path {
                    WorkspaceModel.mostRecentKeyFolderPath = path
                    workspace.rememberAsTheLastWorkingFolder()
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.didBecomeKeyNotification)) { notification in
                // Remember where the teacher is working, so the NEXT new
                // window can open there. A window with no folder yet (this
                // one, freshly opened) must not erase the memory.
                guard (notification.object as? NSWindow) === workspace.window else {
                    return
                }
                // The teacher is back at this window: a tip may be due.
                TipsModel.shared.askSoon()
                TipsModel.shared.readThePagesAgain(for: workspace)
                if let path = workspace.workspaceURL?.path {
                    WorkspaceModel.mostRecentKeyFolderPath = path
                    // And for the next LAUNCH: the last working folder is
                    // the one last in front, not the one last chosen (#311).
                    workspace.rememberAsTheLastWorkingFolder()
                }
            }
            // A window can be key before Plantoir is the active app (#851).
            .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
                TipsModel.shared.askSoon()
            }
            // A sheet or alert on THIS window greys every menu verb (#457):
            // a menu key equivalent fires behind a sheet otherwise. AppKit's
            // own notifications rather than each presenter's state, because
            // the window has a dozen presenters and this sees all of them.
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.willBeginSheetNotification)) { notification in
                if (notification.object as? NSWindow) === workspace.window {
                    workspace.sheetIsUp = true
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.didEndSheetNotification)) { notification in
                if (notification.object as? NSWindow) === workspace.window {
                    workspace.sheetIsUp = false
                    workspace.goOnWithTheStoppedCommand()
                    TipsModel.shared.askSoon()
                }
            }
            // Whether the folder's drive is connected (#1068, ruling 225.5):
            // looked at as the folder is set, when a drive is connected or
            // disconnected, and when a window comes to the front.
            .onChange(of: workspace.workspaceURL, initial: true) {
                workspace.lookAtTheFoldersDrive()
            }
            .modifier(LooksAgainAtDeployFolders {
                workspace.lookAtTheFoldersDrive()
                workspace.lookAtTheMaterials()
            })
            .onChange(of: workspace.folderIsAway) {
                workspace.theFoldersDriveWentOrCameBack()
            }
            .onDisappear {
                WorkspaceModel.unregisterWindowModel(workspace)
            }
    }

    // MARK: - Functions

    /// Finds this window's folder by its frame, trying at hand-over, at
    /// every move or resize, and when macOS has finished restoring windows;
    /// gives up to the next remembered folder by order only after that, and
    /// never to a folder remembered at another open window's frame
    /// (`WindowClaimRound`, #998: this used to retry every 150 ms). The
    /// claimant claims at most once, and claims close shortly after launch
    /// — a window opened mid-session inherits nothing.
    ///
    /// A window that has already settled its folder — decided in onAppear
    /// — never claims, and never reaches the give-up: one decision per
    /// window (#311 review B1). Before that rule the give-up's "harmless
    /// backstop" could have become a second decision, putting a window
    /// whose folder had gone onto a sibling's folder and wiping the
    /// sentence that said why.
    func attemptClaim(for window: NSWindow) {
        let round: WindowClaimRound = WindowClaimRound(
            claimant: claimant,
            frame: {
                return NSStringFromRect(window.frame)
            },
            windowHasSettled: {
                return workspace.hasSettledItsFolder
            },
            otherWindowFrames: {
                var frames: [String] = []
                for other in NSApp.windows where other !== window {
                    frames.append(NSStringFromRect(other.frame))
                }
                return frames
            },
            adopt: { entry, how in
                adopt(entry, how: how)
            },
            settleWithNoEntry: {
                workspace.settleItsFolder()
            }
        )
        round.begin(watching: window)
    }

    /// Takes a remembered window as this window's own.
    ///
    /// Through `reopen`, the one route by which a window gets a remembered
    /// folder back — so a folder gone, in the Trash, on a drive not plugged
    /// in, unreadable or out of the builder's reach is said in one sentence
    /// rather than silently skipped.
    func adopt(_ entry: WindowFolderMemory.Entry, how detail: String) {
        let reopened: Bool = workspace.reopen(
            RememberedFolder(path: entry.path, bookmark: entry.bookmark),
            occasion: .rememberedWindow
        )
        // The sidebar as it was left — only when the folder came back: the
        // same courses unfolded, the Archived group open if it was, and the
        // same course or section selected.
        if reopened {
            workspace.expandedCourseCodes = Set(entry.expandedCourses)
            workspace.isShowingArchived = entry.archivedExpanded
            workspace.expandedArchivedGroups = Set(entry.expandedArchivedGroups)
            workspace.expandedArchivedCourses = Set(entry.expandedArchivedCourses)
            workspace.isShowingBackups = entry.backupsExpanded
            workspace.isShowingReferenceCourses = entry.referenceExpanded
            workspace.expandedReferenceYears = Set(entry.expandedReferenceYears)
            workspace.expandedReferenceGroups = Set(entry.expandedReferenceGroups)
            if let selection = SidebarSelection.fromStorageValue(entry.selection) {
                workspace.selection = selection
            }
        }
        workspace.settleItsFolder()
        let claimedPath: String = LogRedactor.redacting(entry.path)
        AppLog.interface.info("""
            window \(windowIdentity, privacy: .public) claimed \
            "\(claimedPath, privacy: .public)" — \(detail, privacy: .public), \
            expanded: [\(entry.expandedCourses.joined(separator: ","), privacy: .public)], \
            archived: \(entry.archivedExpanded, privacy: .public), \
            selection: "\(entry.selection, privacy: .public)"
            """)
    }
}

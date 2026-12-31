import AppKit
import SwiftUI

/// What the menu bar's File, Course and Section menus read from the window
/// in front (#457), and the one route every item's action takes.
///
/// **The shape is Canopy's**, which `PreviewCommands` already had: a window
/// publishes values through `focusedSceneValue`, the App's `.commands` reads
/// them with `@FocusedValue`, every item DISABLES rather than disappears, and
/// each value is Equatable on what the menu SHOWS and nothing else, so a
/// republish that changes nothing does not rebuild the menu bar.
///
/// **One value per OWNER of the state, not one per menu.** The Course and
/// Section menus need things two different views own: the sidebar (the
/// selection and every sheet a row's menu opens) and the section window (its
/// preview and deploy runners). One value per menu would have had to merge
/// them; moving all of that
/// state into the window's model was a refactor a teacher would never see.
/// So each owner publishes its own, and `MenuSituation` assembles them.
///
/// **Facts, never an action** (#523). These values used to carry closures,
/// left out of `==`. A value that compares equal to the one before it is not
/// published again, so the menu kept the closure of a section that had gone
/// (Publish Pages… did nothing), or of the OTHER window when two were in the
/// same state (Remove Section acted there). A command is asked, when it is
/// chosen, of the front window's own model, and that window's section view
/// or sidebar takes it: `WorkspaceModel.askTheSelectedSection` and
/// `askTheSidebar`. The model is a reference, so two windows never compare
/// equal.
struct SidebarMenuCommands: Equatable {

    // MARK: - Stored properties

    /// The sidebar's half of the situation: the selected row and what is
    /// true of it.
    var situation: SubjectMenuRules.Situation

    /// When the selected section deploys on its own, for the Cancel item's title.
    var scheduledFor: Date?

    /// What the selected course calls its class pages, for the Classes
    /// menu's title: Meetings in a club (#990, Russell, 2026-11-20 evening).
    /// It greys nothing, so it is not part of the situation the rules read.
    var classNoun: ClassNoun
}

/// A command of the Course or Section menu, waiting for the sidebar of the
/// window it was chosen in (#523).
struct SidebarCommandRequest: Equatable, Identifiable {

    // MARK: - Stored properties

    let id: UUID = UUID()
    let item: SubjectMenuRules.Item

    /// The row that was selected when it was chosen: the command is for that
    /// row and no other.
    let selection: SidebarSelection?
}

/// The section window's own buttons, for Section ▸ Preview, Deploy… and Open
/// in Browser — read off the SAME predicates the toolbar uses, so the menu
/// item and the button beside it cannot disagree.
struct SectionSiteCommands: Equatable {

    // MARK: - Stored properties

    var previewIsRunning: Bool
    var previewButtonEnabled: Bool
    var deployButtonEnabled: Bool
    var previewIsShowing: Bool

    /// The deployed folder (#850): it can be opened, and it is shown. Why
    /// Open in Browser is greyed is no longer said under the item (#990,
    /// Russell's ruling Q14: no grey text rows in the menus).
    var deployedFolderReady: Bool = false
    var deployedFolderShown: Bool = false

    /// Check Website (#1233): there is a website to check, and it is being
    /// checked now.
    var hasWebsiteToCheck: Bool = false
    var websiteCheckIsRunning: Bool = false

    /// The assistant's functions (#457 batch B): one of them is running on
    /// this section.
    var verbIsRunning: Bool = false

    /// Where a press of Preview opens by default (#504) — Settings ▸ Preview,
    /// read by the section window. Here because the menu item's TITLE
    /// follows it ("Preview" or "Preview at Last Viewed").
    var previewOpensAt: PreviewOpensAt = .frontPage
}

extension FocusedValues {

    /// The sidebar of the window in front.
    @Entry var sidebarMenu: SidebarMenuCommands?

    /// The section window in front, when a section is showing.
    @Entry var sectionSiteMenu: SectionSiteCommands?
}

/// The whole situation, assembled from what the window in front publishes.
enum MenuSituation {

    // MARK: - Functions

    static func assemble(
        workspace: WorkspaceModel?,
        sidebar: SidebarMenuCommands?,
        site: SectionSiteCommands?,
        previewController: WebPreviewController?
    ) -> SubjectMenuRules.Situation {
        guard let workspace else {
            return SubjectMenuRules.Situation()
        }
        var situation: SubjectMenuRules.Situation = sidebar?.situation ?? SubjectMenuRules.Situation()
        situation.hasFolder = workspace.workspaceURL != nil && !workspace.isShowingPicker
        situation.folderIsAway = workspace.folderIsAway
        situation.folderGettingReady = workspace.folderIsGettingReady
        situation.sheetIsUp = workspace.sheetIsUp
        if let site {
            situation.previewButtonEnabled = site.previewButtonEnabled
            situation.deployButtonEnabled = site.deployButtonEnabled
            situation.previewIsShowing = site.previewIsShowing
            situation.previewIsRunning = site.previewIsRunning
            situation.deployedFolderReady = site.deployedFolderReady
            situation.deployedFolderShown = site.deployedFolderShown
            situation.verbIsRunning = site.verbIsRunning
            situation.hasWebsiteToCheck = site.hasWebsiteToCheck
            situation.websiteCheckIsRunning = site.websiteCheckIsRunning
        }
        if let previewController {
            situation.previewIsShowing = true
            situation.canGoBack = previewController.canGoBack
            situation.canGoForward = previewController.canGoForward
        }
        return situation
    }
}

/// The one way a menu item's action runs.
///
/// Greying an item is a convenience; THIS is the guard. A menu key
/// equivalent fires while a sheet or alert is attached to its window —
/// measured by the plan review, a real ⇧⌘D through `NSApp.sendEvent` ran
/// Deploy behind a sheet — so the window is asked again at the moment the
/// item runs, and nothing happens behind a sheet whatever the menu showed.
enum MenuRoute {

    // MARK: - Stored properties

    /// Tests only: when set, an item that would run is reported here
    /// instead, so a test can press a real key equivalent without starting
    /// a real deploy.
    static var interceptForTests: ((SubjectMenuRules.Item) -> Void)?

    // MARK: - Functions

    /// Whether `window` may act now: nothing attached to it, and the app is
    /// not in a modal session.
    static func windowIsFree(_ window: NSWindow?) -> Bool {
        if NSApp.modalWindow != nil {
            return false
        }
        if let window, window.attachedSheet != nil {
            return false
        }
        return true
    }

    /// Whether `item` needs the working folder of `window`, and that
    /// folder's drive is not connected (#1068, ruling 225.5). By the last
    /// look. The door that follows (`whenTheFolderIsThere`) asks the disk
    /// itself, for a folder that went since, so a slow network drive can hold
    /// the window for a moment there.
    static func waitsForTheDrive(_ item: SubjectMenuRules.Item, in window: NSWindow?) -> Bool {
        guard let window else {
            return false
        }
        for model in WorkspaceModel.windowModels where model.window === window {
            return model.folderIsAway && !SubjectMenuRules.needNoFolder.contains(item)
        }
        return false
    }

    /// The items that never ask whether the folder is there: those that need
    /// none, and Back Up Now, whose own message is true
    /// (`aCommandWhileTheFolderIsAway.keepTheirOwn`; Preview is among the first).
    static let askNoDoor: Set<SubjectMenuRules.Item> = SubjectMenuRules.needNoFolder.union([.backUpNow])

    /// Runs `item` in `window`, unless a sheet or modal window is up, or the
    /// item needs a folder whose drive is not connected. An item that needs
    /// the folder begins only when it is there (#1068, ruling 225.5).
    static func run(_ item: SubjectMenuRules.Item, in window: NSWindow?, action: @escaping @MainActor () -> Void) {
        if !windowIsFree(window) || waitsForTheDrive(item, in: window) {
            NSSound.beep()
            return
        }
        if let interceptForTests {
            interceptForTests(item)
            return
        }
        if !askNoDoor.contains(item), let window {
            for model in WorkspaceModel.windowModels where model.window === window {
                model.whenTheFolderIsThere(action)
                return
            }
        }
        action()
    }
}

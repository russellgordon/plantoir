import AppKit
import Foundation

/// Folder-related actions offered by sidebar context menus.
enum FolderActions {

    // MARK: - Functions

    /// The folder Open in Obsidian reveals for a row — the ONE answer the
    /// section window's toolbar button, the sidebar's context menu and the
    /// menu bar's Course and Section items all use (#457: a menu item and
    /// the button beside it may not disagree). A section reveals its own
    /// folder, for a course kept for reference too; a course row reveals the
    /// course. The vault is the course folder either way.
    static func obsidianFolder(for course: Course, sectionNumber: Int?) -> URL {
        if let sectionNumber {
            return course.sectionDirectoryURL(forSection: sectionNumber)
        }
        return course.directoryURL
    }

    /// Shows the folder inside its parent, selected — what "Show in
    /// Finder" means everywhere in the app, path bar included.
    static func showInFinder(_ folderURL: URL) {
        NSWorkspace.shared.activateFileViewerSelecting([folderURL])
    }

    /// Shows these folders inside their parents, selected together: the
    /// same act as `showInFinder(_:)` for one folder.
    static func showInFinder(_ folderURLs: [URL]) {
        #if DEBUG
        if let revealRecorder = FolderActions.revealRecorder {
            revealRecorder(folderURLs)
            return
        }
        #endif
        NSWorkspace.shared.activateFileViewerSelecting(folderURLs)
    }

    /// Show in Finder on the alert that tells of files a restore set aside
    /// (#873 R3m, Russell's rulings 3 and 8 of 2026-12-07): reveals the
    /// kept folders the alert names, selected in their parent, never opens
    /// them. Two or more are selected together (his answer of that night).
    static func showSetAsideFolders(_ folderURLs: [URL]) {
        FolderActions.showInFinder(folderURLs)
    }

    /// Shows these files in their folder, selected: the kept-file alerts'
    /// Show in Finder (#899 U3c, Russell's ruling of 2026-11-20, night).
    /// Measured that night on this Mac with Finder not showing hidden
    /// files: a file whose name starts with a dot is shown, greyed, and
    /// selected. Finder's settings are never changed.
    ///
    /// A kept file that is no longer there is never asked of Finder, which
    /// would come forward on whatever window it last had and select
    /// nothing (U3c review 3, LOW 2, measured that night): an alert says it
    /// is gone (`FrontPageWording.keptGone`), and Finder shows only what is
    /// still there, if anything is.
    static func showInFinder(files: [URL]) {
        let plan: ShowInFinderPlan = FolderActions.showInFinderPlan(files)
        #if DEBUG
        if let showInFinderRecorder = FolderActions.showInFinderRecorder {
            if !plan.gone.isEmpty {
                FolderActions.goneRecorder?(plan.gone)
            }
            if !plan.selected.isEmpty {
                showInFinderRecorder(plan.selected)
            }
            return
        }
        #endif
        if let sentence = plan.alertSentence {
            let alert: NSAlert = NSAlert()
            alert.wearLook(of: .keptPageIsGone)
            alert.messageText = sentence
            for title in plan.alertButtons {
                alert.addButton(withTitle: title)
            }
            alert.runModal()
        }
        if !plan.selected.isEmpty {
            NSWorkspace.shared.activateFileViewerSelecting(plan.selected)
        }
    }

    /// What Show in Finder does for these files, worked out before any
    /// window is touched, so the path the app takes (the alert, then
    /// Finder) is the one a test reads (the U4a sweep: the test read only
    /// the recorder's branch).
    struct ShowInFinderPlan: Equatable {

        // MARK: - Stored properties

        /// The names of the kept files that are no longer there.
        let gone: [String]

        /// The alert's sentence, or nil when every file is there.
        let alertSentence: String?

        /// The alert's buttons, in order; empty with no alert.
        let alertButtons: [String]

        /// What Finder is asked to select; empty when nothing is there.
        let selected: [URL]
    }

    static func showInFinderPlan(_ files: [URL]) -> ShowInFinderPlan {
        let found: (there: [URL], gone: [String]) = FolderActions.whatIsStillThere(files)
        if found.gone.isEmpty {
            return ShowInFinderPlan(gone: [], alertSentence: nil, alertButtons: [], selected: found.there)
        }
        return ShowInFinderPlan(
            gone: found.gone, alertSentence: FrontPageWording.keptGone(found.gone),
            alertButtons: ["OK"], selected: found.there
        )
    }

    /// Of these files, those still there, and the names of those that are
    /// not (a link that leads nowhere counts as not there).
    static func whatIsStillThere(_ files: [URL]) -> (there: [URL], gone: [String]) {
        var there: [URL] = []
        var gone: [String] = []
        for file in files {
            if FileManager.default.fileExists(atPath: file.path) {
                there.append(file)
            } else {
                gone.append(FolderActions.nameToSay(of: file))
            }
        }
        return (there: there, gone: gone)
    }

    /// The name a teacher reads for a kept file: a page's without its `.md`,
    /// as the alert that told of it said (`class-planning.json` →
    /// `todaysClassOnTheFrontPage.fill`, #1068); any other file's whole.
    private static func nameToSay(of file: URL) -> String {
        if file.pathExtension == "md" {
            return file.deletingPathExtension().lastPathComponent
        }
        return file.lastPathComponent
    }

    #if DEBUG
    /// A test through the real window records what Show in Finder was asked
    /// to show, rather than bringing Finder to the front
    /// (`UndoUITestSeam.showInFinderRecord`). Debug builds only.
    static var showInFinderRecorder: (([URL]) -> Void)?

    /// With the recorder set, what the gone-file alert would name.
    static var goneRecorder: (([String]) -> Void)?

    /// With this set, what `showInFinder(_:)` for folders was asked to
    /// reveal is recorded rather than brought up in Finder (#873 R3m).
    static var revealRecorder: (([URL]) -> Void)?
    #endif

    /// Opens a new Terminal window whose working directory is the folder
    /// (the same behaviour as dropping the folder onto Terminal's icon).
    static func openTerminal(at folderURL: URL) {
        let terminalURL: URL = URL(fileURLWithPath: "/System/Applications/Utilities/Terminal.app")
        let configuration: NSWorkspace.OpenConfiguration = NSWorkspace.OpenConfiguration()
        NSWorkspace.shared.open([folderURL], withApplicationAt: terminalURL, configuration: configuration)
    }

    /// Opens the folder in Obsidian. Obsidian's `open?path=` link only
    /// works for folders inside a vault it already KNOWS — its registry at
    /// `~/Library/Application Support/obsidian/obsidian.json` — so a course
    /// it has never seen is registered first, exactly the way Obsidian's
    /// own "Open folder as vault" writes the entry. A running Obsidian
    /// keeps its vault list in memory, so registering means quitting it
    /// first; doing the quit before the write also stops Obsidian
    /// overwriting the new entry on exit.
    ///
    /// **Obsidian does NOT restore its windows on relaunch** — this said
    /// that it did, and it is measured to be false: with two vaults open,
    /// quitting and then relaunching through `obsidian://open?path=` brings
    /// back only the vault named in the link, and the other stays closed.
    /// So every vault that was open is noted first and opened again
    /// afterwards, the asked-for one last so it lands in front.
    ///
    /// Answers `.mustCloseFirst` when nothing was handed over because Obsidian
    /// is running and has never seen the course (#995): the caller asks first.
    @discardableResult
    static func openInObsidian(revealing folderURL: URL, vaultURL: URL) -> ObsidianHandOver {
        let target: URL = FolderActions.obsidianTarget(forFolder: folderURL, vaultURL: vaultURL)
        return FolderActions.open(target: target, vaultURL: vaultURL)
    }

    /// Opens one PAGE in Obsidian — Course Settings' How I Teach row (#329).
    ///
    /// The same registering, quitting and reopening as `openInObsidian`, but
    /// the page is its own target: `obsidianTarget` is for FOLDERS, and a
    /// page handed to it would be looked for as `<page>/index.md`, not found,
    /// and replaced by the vault — opening the course, not the page.
    @discardableResult
    static func openPageInObsidian(_ pageURL: URL, vaultURL: URL) -> ObsidianHandOver {
        return FolderActions.open(target: FolderActions.pageTarget(pageURL, vaultURL: vaultURL), vaultURL: vaultURL)
    }

    /// What a page's link points at: the page itself.
    static func pageTarget(_ pageURL: URL, vaultURL: URL) -> URL {
        return pageURL
    }

    /// Opens a file (or a vault) in Obsidian, registering the vault first
    /// when Obsidian has never seen it — the body both doors share.
    ///
    /// **Never closes Obsidian (#995, D21).** Until #995 a course Obsidian
    /// had never seen was registered by quitting a running Obsidian here,
    /// with every vault it had open, and nobody was asked. Now that case
    /// does nothing at all: the route (`WorkspaceModel.openObsidian`) asks
    /// first, and on the answer "Close Obsidian and Open" closes it and
    /// adds the course (`registerWithDefaults` below), after which the
    /// course IS registered and this opens it straight away. The guard here is the
    /// backstop for the one moment the route cannot see: Obsidian started
    /// between its check and this call. It answers `.mustCloseFirst` then, and the
    /// route asks the question instead of doing nothing. `.notAdded` when the
    /// course could not be added: the route tries again, then says so.
    private static func open(target: URL, vaultURL: URL) -> ObsidianHandOver {
        if obsidianIsOutOfReach {
            return .refused
        }
        return FolderActions.open(
            target: target,
            vaultURL: vaultURL,
            registryFileURL: FolderActions.obsidianRegistryFileURL,
            running: FolderActions.obsidianIsRunning,
            handOver: FolderActions.handOver
        )
    }

    /// The same, with Obsidian's list, whether it runs, and the hand-over
    /// itself given, so a test never reaches the teacher's Obsidian.
    static func open(
        target: URL,
        vaultURL: URL,
        registryFileURL: URL,
        running: Bool,
        handOver: (URL) -> ObsidianHandOver
    ) -> ObsidianHandOver {
        guard let obsidianLink = FolderActions.obsidianURL(forFolder: target) else {
            return .refused
        }
        let registryData: Data? = try? Data(contentsOf: registryFileURL)
        if FolderActions.folderIsInRegisteredVault(target.path, registryData: registryData) {
            if !running {
                // While Obsidian is closed its saved layout can be improved:
                // auto-reveal makes the folder highlight when the page opens.
                FolderActions.enableAutoRevealInLayout(ofVault: vaultURL)
            }
            return handOver(obsidianLink)
        }
        if running {
            return .mustCloseFirst
        }
        // Obsidian is not running, so its list can be written without
        // closing anything: it reads the list fresh when the link starts it.
        // Not added: Obsidian would not know the course, and the link would
        // only show Obsidian's own error, so it is not handed over (#1008).
        do {
            try FolderActions.registerWithDefaults(vaultURL: vaultURL, registryFileURL: registryFileURL)
        } catch {
            return .notAdded
        }
        return handOver(obsidianLink)
    }

    /// Hands the Mac one of Obsidian's links, and answers whether it took it
    /// (#721): until then the answer was thrown away, so a press that opened
    /// nothing was reported as one that had.
    private static func handOver(_ obsidianLink: URL) -> ObsidianHandOver {
        if NSWorkspace.shared.open(obsidianLink) {
            return .handedOver
        }
        return .refused
    }

    /// Seeds the defaults, turns on auto-reveal and adds the vault to the
    /// list: the writes that may happen only while Obsidian is closed.
    /// Throws when the vault could not be added to the list (#1008).
    static func registerWithDefaults(
        vaultURL: URL,
        registryFileURL: URL = FolderActions.obsidianRegistryFileURL
    ) throws {
        FolderActions.seedObsidianDefaultsIfMissing(inVault: vaultURL)
        FolderActions.enableAutoRevealInLayout(ofVault: vaultURL)
        try FolderActions.registerVault(at: vaultURL, registryFileURL: registryFileURL)
    }

    /// The flag a run with its own state folder gives to use the real
    /// Obsidian after all (#817).
    nonisolated static let reachObsidianFlag: String = "--reach-obsidian"

    /// Whether this process leaves Obsidian alone (#817): it neither looks
    /// for it nor opens or closes it.
    ///
    /// A process that keeps its state away from the real home reads and
    /// writes its OWN copy of Obsidian's list, which the real Obsidian never
    /// sees. Until #817 it still drove the real one, so a press could close
    /// the teacher's Obsidian and hand it a course it had no vault for. Such
    /// a run treats Obsidian as not installed and not running.
    static var obsidianIsOutOfReach: Bool {
        return obsidianIsOutOfReach(
            isRedirected: RealHome.isRedirected, arguments: ProcessInfo.processInfo.arguments
        )
    }

    /// The rule behind `obsidianIsOutOfReach`, as a pure function.
    nonisolated static func obsidianIsOutOfReach(isRedirected: Bool, arguments: [String]) -> Bool {
        if !isRedirected {
            return false
        }
        return !arguments.contains(reachObsidianFlag)
    }

    /// Whether Obsidian is running right now.
    static var obsidianIsRunning: Bool {
        if obsidianIsOutOfReach {
            return false
        }
        return !FolderActions.runningObsidians().isEmpty
    }

    /// Turns on the File Explorer's "auto-reveal current file" in a vault's
    /// saved layout, so opening a section's page highlights its folder in
    /// Obsidian's sidebar. Obsidian rebuilds the layout on a vault's FIRST
    /// open (a pre-seeded one is discarded — verified live) and holds it in
    /// memory while running, so this only helps when Obsidian is closed and
    /// the layout already exists: from the second open onward.
    static func enableAutoRevealInLayout(ofVault vaultURL: URL) {
        let layoutFileURL: URL = vaultURL.appendingPathComponent(".obsidian/workspace.json")
        guard let layoutData = try? Data(contentsOf: layoutFileURL) else {
            return
        }
        guard let layout = try? JSONSerialization.jsonObject(with: layoutData) else {
            return
        }
        let improved: Any = FolderActions.layoutEnablingAutoReveal(layout)
        guard let improvedData = try? JSONSerialization.data(withJSONObject: improved) else {
            return
        }
        try? improvedData.write(to: layoutFileURL)
    }

    /// The same layout with every File Explorer's `autoReveal` set true and
    /// nothing else touched.
    static func layoutEnablingAutoReveal(_ node: Any) -> Any {
        if let dictionary = node as? [String: Any] {
            var result: [String: Any] = [:]
            for (key, value) in dictionary {
                result[key] = FolderActions.layoutEnablingAutoReveal(value)
            }
            if let state = result["state"] as? [String: Any],
               state["type"] as? String == "file-explorer" {
                var innerState: [String: Any] = (state["state"] as? [String: Any]) ?? [:]
                innerState["autoReveal"] = true
                var newState: [String: Any] = state
                newState["state"] = innerState
                result["state"] = newState
            }
            return result
        }
        if let array = node as? [Any] {
            var result: [Any] = []
            for element in array {
                result.append(FolderActions.layoutEnablingAutoReveal(element))
            }
            return result
        }
        return node
    }

    /// What the link should point at. Obsidian opens FILES, not folders —
    /// handing it a section's folder gets "File not found" — so a folder
    /// inside the vault is represented by its landing page (`index.md`)
    /// when it has one, and by the vault itself when it does not. The
    /// vault's own folder passes through untouched: a path that IS a
    /// vault opens that vault.
    static func obsidianTarget(forFolder folderURL: URL, vaultURL: URL) -> URL {
        if folderURL.path == vaultURL.path {
            return folderURL
        }
        let landingPage: URL = folderURL.appendingPathComponent("index.md")
        if FileManager.default.fileExists(atPath: landingPage.path) {
            return landingPage
        }
        return vaultURL
    }

    // MARK: - Which vaults Obsidian has open

    /// The vaults Obsidian has open RIGHT NOW, or none when nothing is.
    ///
    /// THREE facts have to agree, and the last two are both traps that shipped
    /// as bugs before they were measured:
    ///
    /// 1. **Obsidian is running.** Obvious, and not enough on its own.
    /// 2. **It has a window on screen.** Obsidian marks a vault
    ///    `"open": true` in its registry when the vault opens and does not
    ///    reliably clear the mark when the vault is CLOSED — measured with
    ///    every vault closed and Obsidian still running: no windows at all,
    ///    and one vault still marked open. Without this check a teacher who
    ///    had closed their vaults was told the course was open in Obsidian
    ///    and offered to have it closed for them.
    /// 3. **The registry marks this vault open.** Which of the windows is
    ///    which cannot be known: a window's TITLE names its vault, but
    ///    reading another application's window titles needs the screen
    ///    recording permission, and asking a teacher for that in order to
    ///    rename a folder is out of all proportion. Owner and count need no
    ///    permission, so the count is what is used.
    ///
    /// **What is still imprecise, said plainly.** Marks can over-report while
    /// a window IS on screen: closing one of two vaults cleared its mark
    /// here, closing the other did not. So with one vault genuinely open and
    /// a stale mark beside it, one extra vault may be opened again after a
    /// rename. An extra window is a small price; the alternative is a
    /// permission prompt for every teacher.
    static var openVaultPathsNow: [String] {
        return FolderActions.openVaultPaths(
            obsidianRunning: FolderActions.obsidianIsRunning,
            windowCount: FolderActions.obsidianWindowCount(),
            registryData: try? Data(contentsOf: FolderActions.obsidianRegistryFileURL)
        )
    }

    /// The rule behind `openVaultPathsNow`, as a pure function: the marks in
    /// the registry count only while Obsidian is running with a window on
    /// screen.
    nonisolated static func openVaultPaths(obsidianRunning: Bool, windowCount: Int, registryData: Data?) -> [String] {
        if !obsidianRunning {
            return []
        }
        if windowCount == 0 {
            return []
        }
        return FolderActions.openVaultPaths(registryData: registryData)
    }

    /// How many ordinary windows Obsidian has on screen.
    ///
    /// Asked of the window server, which hands out an owner and a size to
    /// anybody. Only the window's NAME is privileged, and the name is the one
    /// thing this does not need.
    static func obsidianWindowCount() -> Int {
        var obsidianProcessIDs: Set<pid_t> = []
        for application in NSRunningApplication.runningApplications(withBundleIdentifier: "md.obsidian") {
            obsidianProcessIDs.insert(application.processIdentifier)
        }
        if obsidianProcessIDs.isEmpty {
            return 0
        }
        let listed: CFArray? = CGWindowListCopyWindowInfo(
            [.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID
        )
        guard let windows = listed as? [[String: Any]] else {
            return 0
        }

        var count: Int = 0
        for window in windows {
            guard let owner = window[kCGWindowOwnerPID as String] as? pid_t else {
                continue
            }
            if !obsidianProcessIDs.contains(owner) {
                continue
            }
            // Layer zero is an ordinary window. Menus, tooltips and panels
            // sit above it, and counting those would put us back where we
            // started.
            guard let layer = window[kCGWindowLayer as String] as? Int else {
                continue
            }
            if layer != 0 {
                continue
            }
            count += 1
        }
        return count
    }

    /// The paths marked open in a registry. Split out from
    /// `openVaultPathsNow` so the parsing can be tested without an
    /// Obsidian on the machine.
    nonisolated static func openVaultPaths(registryData: Data?) -> [String] {
        guard let registryData else {
            return []
        }
        guard let registry = try? JSONSerialization.jsonObject(with: registryData) as? [String: Any] else {
            return []
        }
        guard let vaults = registry["vaults"] as? [String: Any] else {
            return []
        }
        var paths: [String] = []
        for vaultEntry in vaults.values {
            guard let vault = vaultEntry as? [String: Any] else {
                continue
            }
            guard let vaultPath = vault["path"] as? String else {
                continue
            }
            if vault["open"] as? Bool == true {
                paths.append(vaultPath)
            }
        }
        // Sorted so the order is the same every time it is asked, which
        // makes the reopening order — and a test — predictable.
        paths.sort()
        return paths
    }

    /// Whether moving a course's folder would leave Obsidian showing files
    /// that are no longer there.
    ///
    /// True only when an open vault IS the course's folder, or sits inside
    /// it. A vault that CONTAINS the course — a teacher who opened the whole
    /// `courses` folder as one vault — is not affected: its own root does
    /// not move, and Obsidian follows a rename inside a vault perfectly
    /// well. It is the vault's own root moving out from under the watcher
    /// that strands it.
    nonisolated static func openVaultWouldBeStranded(byMoving folderPath: String, openVaultPaths: [String]) -> Bool {
        for vaultPath in openVaultPaths {
            if vaultPath == folderPath || vaultPath.hasPrefix(folderPath + "/") {
                return true
            }
        }
        return false
    }

    /// Opens each of these vaults again, in order — so the LAST one named
    /// is the one left in front.
    static func reopenVaults(_ vaultPaths: [String]) {
        if obsidianIsOutOfReach {
            return
        }
        for vaultPath in vaultPaths {
            guard let link = FolderActions.obsidianURL(forFolder: URL(fileURLWithPath: vaultPath)) else {
                continue
            }
            NSWorkspace.shared.open(link)
        }
    }

    /// The same path with one of its ancestors renamed — used to work out
    /// where a vault has ended up after the course folder it is (or sits
    /// inside) has moved.
    static func path(_ path: String, movedFrom oldFolder: String, to newFolder: String) -> String {
        if path == oldFolder {
            return newFolder
        }
        if path.hasPrefix(oldFolder + "/") {
            return newFolder + String(path.dropFirst(oldFolder.count))
        }
        return path
    }

    /// Points a vault's registry entry at where its folder has moved to,
    /// keeping the SAME entry.
    ///
    /// Keeping the entry rather than adding a second one matters twice
    /// over: Obsidian's list stays the length the teacher expects, and no
    /// dead entry is left pointing at a folder that no longer exists.
    /// Verified end to end — quit, move the folder, repoint, reopen — and
    /// the vault comes back with its list unchanged.
    static func registryData(afterMovingVaultsUnder oldFolder: String, to newFolder: String, in registryData: Data?) -> Data? {
        guard let registryData else {
            return nil
        }
        guard var registry = try? JSONSerialization.jsonObject(with: registryData) as? [String: Any] else {
            return nil
        }
        guard let vaults = registry["vaults"] as? [String: Any] else {
            return nil
        }
        var moved: [String: Any] = [:]
        for (identifier, vaultEntry) in vaults {
            guard var vault = vaultEntry as? [String: Any] else {
                moved[identifier] = vaultEntry
                continue
            }
            if let vaultPath = vault["path"] as? String {
                vault["path"] = FolderActions.path(vaultPath, movedFrom: oldFolder, to: newFolder)
            }
            moved[identifier] = vault
        }
        registry["vaults"] = moved
        return try? JSONSerialization.data(withJSONObject: registry)
    }

    /// Writes the repointed registry back, whole or not at all: a full disk
    /// or a crash part way leaves the teacher's list as it was (#1008).
    static func repointVaults(
        under oldFolder: String,
        to newFolder: String,
        registryFileURL: URL = FolderActions.obsidianRegistryFileURL
    ) {
        guard let updated = FolderActions.registryData(
            afterMovingVaultsUnder: oldFolder,
            to: newFolder,
            in: try? Data(contentsOf: registryFileURL)
        ) else {
            return
        }
        try? updated.write(to: registryFileURL, options: .atomic)
    }

    /// Where Obsidian keeps its list of known vaults.
    ///
    /// Through `RealHome.forFiles` (#264), so under the unit suite the rename
    /// paths read and write a throwaway copy — never the real list, which
    /// they WRITE when Obsidian is open with a window.
    static var obsidianRegistryFileURL: URL {
        return RealHome.forFiles
            .appendingPathComponent("Library/Application Support/obsidian/obsidian.json")
    }

    /// Whether the folder sits inside (or is) a vault Obsidian already
    /// knows about.
    static func folderIsInRegisteredVault(_ folderPath: String, registryData: Data?) -> Bool {
        guard let registryData else {
            return false
        }
        guard let registry = try? JSONSerialization.jsonObject(with: registryData) as? [String: Any] else {
            return false
        }
        guard let vaults = registry["vaults"] as? [String: Any] else {
            return false
        }
        for vaultEntry in vaults.values {
            guard let vault = vaultEntry as? [String: Any] else {
                continue
            }
            guard let vaultPath = vault["path"] as? String else {
                continue
            }
            if folderPath == vaultPath || folderPath.hasPrefix(vaultPath + "/") {
                return true
            }
        }
        return false
    }

    /// The registry with one more vault in it — built from the existing
    /// data so every vault the teacher already has is preserved, or from
    /// nothing when Obsidian has never made a registry at all. Nil when the
    /// data is there but cannot be read, or holds its vaults in a shape
    /// Plantoir does not know: a new registry would lose them all (#1008).
    static func registryData(afterRegisteringVaultAt vaultPath: String, in registryData: Data?, identifier: String, timestamp: Int) -> Data? {
        var registry: [String: Any] = [:]
        if let registryData {
            guard let existing = try? JSONSerialization.jsonObject(with: registryData) as? [String: Any] else {
                return nil
            }
            registry = existing
        }
        var vaults: [String: Any] = [:]
        if let alreadyThere = registry["vaults"] {
            guard let known = alreadyThere as? [String: Any] else {
                return nil
            }
            vaults = known
        }
        vaults[identifier] = ["path": vaultPath, "ts": timestamp]
        registry["vaults"] = vaults
        return try? JSONSerialization.data(withJSONObject: registry)
    }

    /// Why a vault could not be added to Obsidian's registry (#1008).
    enum RegisteringProblem: Error {

        /// The registry is there but cannot be read, or is not a list.
        case theListCannotBeRead
    }

    /// Adds the vault to Obsidian's registry on disk, unless it is in it.
    ///
    /// Throws when it cannot (#1008): until then a failed write was
    /// swallowed, and the course "opened" without being in the list. A
    /// registry that is there but cannot be read is never replaced: a new
    /// one would hold this vault alone, and every other vault the teacher
    /// has would be gone from Obsidian. The write is whole or not at all, so
    /// a full disk leaves the old list as it was.
    static func registerVault(at vaultURL: URL, registryFileURL: URL) throws {
        var existingData: Data? = nil
        if FileManager.default.fileExists(atPath: registryFileURL.path) {
            existingData = try Data(contentsOf: registryFileURL)
        }
        if FolderActions.folderIsInRegisteredVault(vaultURL.path, registryData: existingData) {
            return
        }
        var identifier: String = ""
        for _ in 1...16 {
            identifier.append("0123456789abcdef".randomElement() ?? "0")
        }
        let timestamp: Int = Int(Date().timeIntervalSince1970 * 1000)
        guard let updated = FolderActions.registryData(
            afterRegisteringVaultAt: vaultURL.path,
            in: existingData,
            identifier: identifier,
            timestamp: timestamp
        ) else {
            throw RegisteringProblem.theListCannotBeRead
        }
        try FileManager.default.createDirectory(
            at: registryFileURL.deletingLastPathComponent(),
            withIntermediateDirectories: true
        )
        try updated.write(to: registryFileURL, options: .atomic)
    }

    /// Every Obsidian running now.
    private static func runningObsidians() -> [NSRunningApplication] {
        var running: [NSRunningApplication] = []
        for application in NSRunningApplication.runningApplications(withBundleIdentifier: "md.obsidian") {
            if !application.isTerminated {
                running.append(application)
            }
        }
        return running
    }

    /// Asks Obsidian to quit, as its own Quit does, and returns at once: a
    /// question of its own may be on screen, and it is never forced.
    static func askObsidianToQuit() {
        if obsidianIsOutOfReach {
            return
        }
        for application in FolderActions.runningObsidians() {
            application.terminate()
        }
    }

    /// Returns once no Obsidian is running, however long that takes and
    /// however it comes to close (#1008).
    static func waitUntilObsidianHasClosed() async {
        if obsidianIsOutOfReach {
            return
        }
        await FolderActions.waitUntilClosed(
            notices: NSWorkspace.shared.notificationCenter,
            running: {
                var identifiers: Set<pid_t> = []
                for application in FolderActions.runningObsidians() {
                    identifiers.insert(application.processIdentifier)
                }
                return identifiers
            }
        )
    }

    /// The wait itself: on the notice the Mac sends every app when another
    /// one quits, never by looking again on a timer. Listening starts before
    /// the first look, so a quit between the two is not missed. A process
    /// whose notice has come counts as gone even where the Mac's own list of
    /// running apps has not caught up. Cancelling the task ends the wait.
    static func waitUntilClosed(notices: NotificationCenter, running: @MainActor () -> Set<pid_t>) async {
        let (quits, continuation) = AsyncStream<pid_t>.makeStream()
        let listener: NSObjectProtocol = notices.addObserver(
            forName: NSWorkspace.didTerminateApplicationNotification, object: nil, queue: nil
        ) { notice in
            if let gone = notice.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication {
                continuation.yield(gone.processIdentifier)
            }
        }
        defer {
            notices.removeObserver(listener)
        }
        var gone: Set<pid_t> = []
        if running().isEmpty {
            return
        }
        for await identifier in quits {
            gone.insert(identifier)
            if running().subtracting(gone).isEmpty {
                return
            }
        }
    }

    /// Quits Obsidian and waits for it to be gone, so the registry write
    /// that follows cannot be overwritten and the relaunch reads it fresh.
    static func quitObsidianAndWait() async {
        if obsidianIsOutOfReach {
            return
        }
        // Whoever asks for this quit opens again what Obsidian had open.
        ObsidianWait.forgetTheCancelledOne()
        let obsidianBundleID: String = "md.obsidian"
        let running: [NSRunningApplication] = NSRunningApplication.runningApplications(withBundleIdentifier: obsidianBundleID)
        if running.isEmpty {
            return
        }
        for application in running {
            application.terminate()
        }
        var attemptsLeft: Int = 50
        while attemptsLeft > 0 {
            try? await Task.sleep(nanoseconds: 100_000_000)
            if NSRunningApplication.runningApplications(withBundleIdentifier: obsidianBundleID).isEmpty {
                return
            }
            attemptsLeft -= 1
        }
    }

    /// Copies the toolchain's bundled `.obsidian` defaults into a vault
    /// that has none — the same defaults every wizard-built course gets,
    /// so attachments land in Media rather than beside the notes.
    static func seedObsidianDefaultsIfMissing(inVault vaultURL: URL) {
        let fileManager: FileManager = FileManager.default
        let destination: URL = vaultURL.appendingPathComponent(".obsidian")
        if fileManager.fileExists(atPath: destination.path) {
            return
        }
        guard let resourceURL = Bundle.main.resourceURL else {
            return
        }
        let bundledDefaults: URL = resourceURL.appendingPathComponent("support/obsidian_defaults/.obsidian")
        if fileManager.fileExists(atPath: bundledDefaults.path) {
            try? fileManager.copyItem(at: bundledDefaults, to: destination)
        }
    }

    /// The `obsidian://open?path=…` link for a folder, with the path
    /// properly percent-encoded.
    static func obsidianURL(forFolder folderURL: URL) -> URL? {
        var components: URLComponents = URLComponents()
        components.scheme = "obsidian"
        components.host = "open"
        components.queryItems = [URLQueryItem(name: "path", value: folderURL.path)]
        // The query encoder leaves '+' raw (#518). Obsidian 1.13.7 and 1.14.4
        // happen to read it as '+' (they decode with decodeURIComponent —
        // measured on an isolated Obsidian, both spellings opened
        // "C++ Basics.md"), but to a form-style parser a raw '+' is a space,
        // so the link is written so that it does not matter which reads it.
        // Every other character is already escaped.
        if let query = components.percentEncodedQuery {
            components.percentEncodedQuery = query.replacingOccurrences(of: "+", with: "%2B")
        }
        return components.url
    }

    /// Whether anything on this Mac answers `obsidian://` links — the
    /// menu item and button stay visible either way, but a click can only
    /// do something when Obsidian is installed.
    static var obsidianIsInstalled: Bool {
        if obsidianIsOutOfReach {
            return false
        }
        guard let probe = URL(string: "obsidian://open") else {
            return false
        }
        return NSWorkspace.shared.urlForApplication(toOpen: probe) != nil
    }
}

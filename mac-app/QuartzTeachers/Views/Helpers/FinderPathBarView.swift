import AppKit
import Observation
import SwiftUI
import UniformTypeIdentifiers

/// What the disk said about one folder of a trail.
struct FolderCrumb: Sendable {

    // MARK: - Stored properties

    let isThere: Bool

    /// The name the Finder shows, such as "Macintosh HD" for "/".
    let name: String

    let icon: NSImage
}

/// What was found the last time each folder of a trail was looked at, one
/// answer for the whole app.
///
/// The disk is asked off the main actor, because a network drive that has
/// stopped answering can hold the question for half a minute. Meanwhile the
/// last answer stands. A trail's folders are asked about one after another,
/// so a drive that does not answer holds one thread and not one per folder.
@Observable
@MainActor
final class FolderCrumbLooks {

    // MARK: - Stored properties

    static let shared: FolderCrumbLooks = FolderCrumbLooks()

    /// The last answer for each folder looked at, by its path.
    private(set) var crumbs: [String: FolderCrumb] = [:]

    /// The trails being looked at now.
    @ObservationIgnored private var beingLookedAt: Set<[String]> = []

    /// Trails asked about again while a look was running. That look may have
    /// started before the drive came back, so another follows it.
    @ObservationIgnored private var askedAgain: Set<[String]> = []

    /// Asks the disk about one folder. A test hands in its own.
    @ObservationIgnored private let askAbout: @Sendable (String) -> FolderCrumb

    // MARK: - Initializer

    init(askAbout: @escaping @Sendable (String) -> FolderCrumb = FolderCrumbLooks.askTheDisk) {
        self.askAbout = askAbout
    }

    // MARK: - Functions

    /// A folder that is gone gets a plain folder's icon: the Finder's own
    /// lookup would draw a blank document.
    nonisolated static func askTheDisk(path: String) -> FolderCrumb {
        let isThere: Bool = FileManager.default.fileExists(atPath: path)
        var icon: NSImage = NSWorkspace.shared.icon(for: UTType.folder)
        if isThere {
            icon = NSWorkspace.shared.icon(forFile: path)
        }
        return FolderCrumb(isThere: isThere, name: FileManager.default.displayName(atPath: path), icon: icon)
    }

    /// Looks at a trail's folders again and returns at once; each answer
    /// arrives in `crumbs`.
    func look(atTrail paths: [String]) {
        if beingLookedAt.contains(paths) {
            askedAgain.insert(paths)
            return
        }
        beingLookedAt.insert(paths)
        Task { @MainActor in
            await askAboutEach(of: paths)
            while askedAgain.remove(paths) != nil {
                await askAboutEach(of: paths)
            }
            beingLookedAt.remove(paths)
        }
    }

    private func askAboutEach(of paths: [String]) async {
        let askAbout: @Sendable (String) -> FolderCrumb = self.askAbout
        for path in paths {
            crumbs[path] = await Task.detached(priority: .userInitiated) {
                return askAbout(path)
            }.value
        }
    }

    /// What a crumb shows: the last answer, or, before the first one, a plain
    /// folder with the name its path gives it.
    func crumb(forFolder path: String) -> FolderCrumb {
        if let known = crumbs[path] {
            return known
        }
        return FolderCrumb(
            isThere: true, name: (path as NSString).lastPathComponent, icon: NSWorkspace.shared.icon(for: UTType.folder)
        )
    }
}

/// Shows a folder's location the way Finder's Path Bar does: each
/// ancestor folder with its real Finder icon and localized name,
/// separated by chevrons (Macintosh HD › Users › … › folder).
///
/// The one trail in the app: the working folder's at the bottom of the main
/// window, and a course's deploy folder in its settings (#986).
struct FinderPathBarView: View {

    // MARK: - Stored properties

    let folderURL: URL

    /// True when the folder itself is gone or cannot be used: its crumb is a
    /// folder with a question mark, as the Dock shows for an item it can't
    /// find.
    var lastCrumbIsQuestioned: Bool = false

    var identifier: String = "finderPathBar"

    /// What is known about each folder. Drawing reads it and never asks the
    /// disk.
    var looks: FolderCrumbLooks = FolderCrumbLooks.shared

    // MARK: - Computed properties

    /// Every ancestor path from the volume root down to the folder.
    var ancestorPaths: [String] {
        return FinderPathBarView.ancestorPaths(for: folderURL)
    }

    // MARK: - Body

    var body: some View {
        // Three forms of the same row, and the FIRST that fits is used.
        //
        // Finder's own answer to a path too long for the space is not an
        // ellipsis and not a scroll: it drops the ancestors' NAMES and keeps
        // their icons and chevrons, so the depth of the path and the folder's
        // own name both survive. Measured against the real Finder at five
        // window widths on 2026-09-09 — it shrinks the middle names first,
        // then goes icon-only from the left, keeping the volume and the last
        // crumb or two named longest.
        //
        // Two things it does are deliberately NOT copied. The intermediate
        // step, where middle names shrink before they vanish, needs
        // per-crumb width negotiation for a state a teacher passes through
        // rather than sits in. And at its narrowest Finder clips the TAIL,
        // losing the folder's own name — which is the exact defect fixed
        // here on 2026-09-05 (an iCloud path cut off before the one crumb
        // that differs between a teacher's folders). So the last resort is
        // this bar's own rule instead: scroll, anchored at the end.
        ViewThatFits(in: .horizontal) {
            pathRow
            collapsedRow
            scrollingCollapsedRow
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Folder location: \(folderURL.path)")
        .accessibilityIdentifier(identifier)
        .onChange(of: folderURL, initial: true) { _, newFolderURL in
            looks.look(atTrail: FinderPathBarView.ancestorPaths(for: newFolderURL))
        }
        .modifier(LooksAgainAtDeployFolders {
            looks.look(atTrail: ancestorPaths)
        })
    }

    /// Every crumb named — what a teacher sees whenever there is room.
    ///
    /// Also rendered directly by snapshot tests, where `ScrollView` cannot
    /// lay out offscreen.
    var pathRow: some View {
        return row(namingEveryCrumb: true)
    }

    /// The ancestors as icons and chevrons, with only the folder itself
    /// named: Finder's answer, and no ellipsis anywhere.
    ///
    /// A hidden name is not a lost one — every crumb keeps its tooltip, its
    /// double-click and its context menu, so hovering still says which folder
    /// an icon is.
    var collapsedRow: some View {
        return row(namingEveryCrumb: false)
    }

    /// The last resort, when even icons and chevrons do not fit: the
    /// collapsed row, scrollable, showing its END rather than its start.
    ///
    /// The folder itself is the part a teacher is looking for, and the start
    /// ("Macintosh HD › Users › …") is the same for every folder they own.
    /// Seen first with an iCloud Drive folder, whose real path runs through
    /// ~/Library/Mobile Documents/com~apple~CloudDocs and was cut off before
    /// reaching the folder's own name.
    var scrollingCollapsedRow: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            collapsedRow
        }
        .defaultScrollAnchor(.trailing)
    }

    /// The icons-chevrons-names row, drawn with every crumb named or with
    /// only the last one named.
    func row(namingEveryCrumb: Bool) -> some View {
        HStack(spacing: 4) {
            ForEach(Array(ancestorPaths.indices), id: \.self) { index in
                if index > 0 {
                    Image(systemName: "chevron.right")
                        .font(.caption2)
                        .foregroundStyle(.tertiary)
                }
                HStack(spacing: 3) {
                    if crumbIsQuestioned(at: index) {
                        Image(systemName: "folder.badge.questionmark")
                            .foregroundStyle(.secondary)
                    } else {
                        Image(nsImage: looks.crumb(forFolder: ancestorPaths[index]).icon)
                            .resizable()
                            .frame(width: 16, height: 16)
                    }
                    if namingEveryCrumb || index == ancestorPaths.count - 1 {
                        Text(looks.crumb(forFolder: ancestorPaths[index]).name)
                            .font(.callout)
                    }
                }
                // Finder's own path bar opens a folder on a double-click and
                // reveals it from the context menu; this one does the same.
                // contentShape makes the gap between icon and name count too.
                .contentShape(Rectangle())
                .onTapGesture(count: 2) {
                    FinderPathBarView.openInFinder(ancestorPaths[index])
                }
                .contextMenu {
                    // No menu for a folder that is not there (#1014).
                    if looks.crumb(forFolder: ancestorPaths[index]).isThere {
                        // Finder's own glyph, as Xcode uses for this action, and
                        // the same symbol wherever this appears in the app.
                        Button("Show in Finder", systemImage: "finder") {
                            FinderPathBarView.revealInFinder(ancestorPaths[index])
                        }
                        // The "opens elsewhere" arrow, as against revealing the
                        // folder inside its parent.
                        Button("Open Folder", systemImage: "arrow.up.forward.app") {
                            FinderPathBarView.openInFinder(ancestorPaths[index])
                        }
                    }
                }
                .help(ancestorPaths[index])
            }
        }
        .padding(.horizontal, 4)
    }

    // MARK: - Functions

    func crumbIsQuestioned(at index: Int) -> Bool {
        return lastCrumbIsQuestioned && index == ancestorPaths.count - 1
    }

    /// Opens a folder in Finder, as double-clicking it there would.
    /// Nothing for a folder that is gone.
    static func openInFinder(_ path: String) {
        guard FileManager.default.fileExists(atPath: path) else {
            return
        }
        NSWorkspace.shared.open(URL(fileURLWithPath: path))
    }

    /// Shows a folder inside its parent, selected — what "Show in Finder"
    /// means everywhere else in the app.
    static func revealInFinder(_ path: String) {
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }

    /// "/Users/x/Desktop/Y" → ["/", "/Users", "/Users/x",
    /// "/Users/x/Desktop", "/Users/x/Desktop/Y"].
    static func ancestorPaths(for url: URL) -> [String] {
        let components: [String] = url.standardizedFileURL.pathComponents
        var result: [String] = []
        var currentPath: String = ""
        for component in components {
            if component == "/" {
                currentPath = "/"
            } else if currentPath == "/" {
                currentPath = "/" + component
            } else {
                currentPath = currentPath + "/" + component
            }
            result.append(currentPath)
        }
        return result
    }
}

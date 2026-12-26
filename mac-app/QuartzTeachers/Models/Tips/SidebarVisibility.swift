import AppKit

/// Whether a window's sidebar is hidden, asked of the split view AppKit
/// draws it in: SwiftUI keeps a hidden sidebar's views, and tells them
/// nothing (measured, #851).
@MainActor
enum SidebarVisibility {

    // MARK: - Functions

    static func isHidden(in window: NSWindow) -> Bool {
        guard let content = window.contentView, let split = splitView(holdingASidebarUnder: content) else {
            return false
        }
        return sidebarItem(of: split)?.isCollapsed ?? false
    }

    /// The sidebar's part of a split view, or nil when it has none.
    static func sidebarItem(of split: NSSplitView) -> NSSplitViewItem? {
        guard let controller = split.delegate as? NSSplitViewController else {
            return nil
        }
        for item in controller.splitViewItems {
            if item.behavior == .sidebar {
                return item
            }
        }
        return nil
    }

    private static func splitView(holdingASidebarUnder view: NSView) -> NSSplitView? {
        if let split = view as? NSSplitView, sidebarItem(of: split) != nil {
            return split
        }
        for child in view.subviews {
            if let found = splitView(holdingASidebarUnder: child) {
                return found
            }
        }
        return nil
    }
}

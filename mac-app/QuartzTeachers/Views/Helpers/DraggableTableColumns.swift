import AppKit
import SwiftUI

/// Lets a person drag a SwiftUI table's columns wider without a sideways
/// scroll bar coming (#1025; HIG, Lists and tables: "Let people resize
/// columns").
///
/// A `TableColumn` has either a set width, which nobody can drag, or a range,
/// and then the table shares its own changes between the columns in half
/// points, which is what brought the sideways bar (#997, D48). So every
/// column but the first keeps a set width, `widths`, and this view, put
/// behind the table, tells the `NSTableView` SwiftUI made that a person may
/// drag them. What one column gains another gives up, so together they fill
/// exactly the width they filled before, and the widths a person chose go
/// back into `widths`, so SwiftUI keeps them.
struct DraggableTableColumns: NSViewRepresentable {

    // MARK: - Stored properties

    /// The set widths of the columns after the first, in order.
    @Binding var widths: [CGFloat]

    /// The narrowest each column may be, the first included.
    let leastWidths: [CGFloat]

    // MARK: - Functions

    func makeNSView(context: Context) -> TableMindingView {
        return TableMindingView(leastWidths: leastWidths, widthsChosen: { chosen in
            widths = chosen
        })
    }

    func updateNSView(_ nsView: TableMindingView, context: Context) {
    }

    // MARK: - Types

    /// The view behind the table: it finds the table in front of it, and
    /// minds its columns for as long as both are there.
    final class TableMindingView: NSView {

        // MARK: - Stored properties

        private let leastWidths: [CGFloat]
        private let widthsChosen: ([CGFloat]) -> Void
        private weak var table: NSTableView?

        /// The columns' widths before the change now being answered.
        private var widthsBefore: [CGFloat] = []

        /// The widths of the columns after the first have changed, and SwiftUI has not been
        /// told yet.
        private var hasWidthsToTell: Bool = false

        /// This view is setting widths itself.
        private var isSettingWidths: Bool = false

        // MARK: - Initializer

        init(leastWidths: [CGFloat], widthsChosen: @escaping ([CGFloat]) -> Void) {
            self.leastWidths = leastWidths
            self.widthsChosen = widthsChosen
            super.init(frame: .zero)
        }

        required init?(coder: NSCoder) {
            return nil
        }

        // MARK: - Functions

        /// A window says it has updated after every event it is given.
        /// SwiftUI sets the columns' limits afresh whenever the table's rows
        /// change, so they are looked at then, before the mouse that moves
        /// to a heading can press it.
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            NotificationCenter.default.removeObserver(self)
            table = nil
            guard let window else {
                return
            }
            NotificationCenter.default.addObserver(
                self, selector: #selector(windowDidUpdate(_:)), name: NSWindow.didUpdateNotification, object: window
            )
        }

        @objc private func windowDidUpdate(_ notice: Notification) {
            mindTheColumns()
        }

        /// Finds the table, tells SwiftUI the widths a person has chosen,
        /// and opens the columns to dragging.
        func mindTheColumns() {
            if table == nil {
                findTheTable()
            }
            guard let table, table.tableColumns.count == leastWidths.count else {
                return
            }
            if !hasWidthsToTell {
                // Not while a person's widths are on their way to SwiftUI.
                fillTheTable(table)
            }
            if hasWidthsToTell {
                hasWidthsToTell = false
                tellTheWidths(of: table)
            }
            widthsBefore = TableMindingView.widths(of: table)
            openToDragging(table)
        }

        private func findTheTable() {
            var ancestor: NSView? = superview
            while let here = ancestor, table == nil {
                table = tableInFront(under: here)
                ancestor = here.superview
            }
            guard let table else {
                return
            }
            // SwiftUI's table is an outline, which has a notice of its own.
            for name in [NSTableView.columnDidResizeNotification, NSOutlineView.columnDidResizeNotification] {
                NotificationCenter.default.addObserver(
                    self, selector: #selector(columnDidResize(_:)), name: name, object: table
                )
            }
            if let shown = table.enclosingScrollView?.contentView {
                shown.postsFrameChangedNotifications = true
                NotificationCenter.default.addObserver(
                    self, selector: #selector(tableDidChangeWidth(_:)), name: NSView.frameDidChangeNotification, object: shown
                )
            }
        }

        /// The table this view is behind: the one drawn where this view is,
        /// never another in the same window.
        private func tableInFront(under view: NSView) -> NSTableView? {
            if let found = view as? NSTableView, let scrollView = found.enclosingScrollView {
                let itsPlace: NSRect = scrollView.convert(scrollView.bounds, to: nil)
                let myPlace: NSRect = convert(bounds, to: nil)
                let middle: NSPoint = NSPoint(x: myPlace.midX, y: myPlace.midY)
                return itsPlace.contains(middle) ? found : nil
            }
            for subview in view.subviews {
                if let found = tableInFront(under: subview) {
                    return found
                }
            }
            return nil
        }

        private static func widths(of table: NSTableView) -> [CGFloat] {
            var found: [CGFloat] = []
            for column in table.tableColumns {
                found.append(column.width)
            }
            return found
        }

        /// Which column gives the room when this one is dragged wider, and
        /// takes it when narrower: the first for all the others, and the
        /// second for the first.
        private static func partner(of index: Int) -> Int {
            return index == 0 ? 1 : 0
        }

        /// A set width leaves a column no room to be dragged. Each may be
        /// dragged until its partner is at its narrowest. The first has no
        /// widest here, because it takes the width added to the sheet.
        private func openToDragging(_ table: NSTableView) {
            var changed: Bool = false
            for index in table.tableColumns.indices {
                let column: NSTableColumn = table.tableColumns[index]
                if index == 0 {
                    continue
                }
                let giving: Int = TableMindingView.partner(of: index)
                let room: CGFloat = max(0, table.tableColumns[giving].width - leastWidths[giving])
                let widest: CGFloat = column.width + room
                if column.resizingMask == .userResizingMask && column.minWidth == leastWidths[index] && column.maxWidth == widest {
                    continue
                }
                column.resizingMask = .userResizingMask
                column.minWidth = leastWidths[index]
                column.maxWidth = widest
                changed = true
            }
            if changed, let header = table.headerView {
                // The pointer over a line between headings follows what can
                // be dragged.
                table.window?.invalidateCursorRects(for: header)
            }
        }

        /// A column changed while the mouse was held on its line: its partner
        /// gives or takes the difference at once.
        @objc private func columnDidResize(_ notice: Notification) {
            guard let table, !isSettingWidths, widthsBefore.count == table.tableColumns.count,
                  let dragged = table.headerView?.resizedColumn, dragged >= 0 else {
                return
            }
            let giving: Int = TableMindingView.partner(of: dragged)
            let together: CGFloat = widthsBefore[dragged] + widthsBefore[giving]
            let widest: CGFloat = together - leastWidths[giving]
            let wanted: CGFloat = table.tableColumns[dragged].width.rounded(.down)
            let given: CGFloat = min(max(wanted, leastWidths[dragged]), widest)
            setWidths([dragged: given, giving: together - given], of: table)
            widthsBefore = TableMindingView.widths(of: table)
            hasWidthsToTell = true
        }

        /// The columns fill the table exactly, whatever the sheet is made:
        /// the first takes all the room added, and gives it up again first;
        /// then the last column gives way, and the one before it, each to
        /// its narrowest. AppKit stops resizing the first column by itself
        /// once a person has dragged one.
        private func fillTheTable(_ table: NSTableView) {
            guard let shown = table.enclosingScrollView?.contentView.bounds.width, shown > 0 else {
                return
            }
            let columns: [NSTableColumn] = table.tableColumns
            let room: CGFloat = (shown - table.rect(ofColumn: columns.count - 1).maxX).rounded(.down)
            if room == 0 {
                return
            }
            if room > 0 {
                setWidths([0: columns[0].width + room], of: table)
                return
            }
            var over: CGFloat = -room
            var narrower: [Int: CGFloat] = [:]
            for index in [0] + columns.indices.dropFirst().reversed() {
                let gives: CGFloat = min(over, max(0, columns[index].width - leastWidths[index]))
                if gives > 0 {
                    narrower[index] = columns[index].width - gives
                    over -= gives
                }
            }
            setWidths(narrower, of: table)
            if narrower.count > 1 || narrower[0] == nil {
                hasWidthsToTell = true
            }
        }

        /// The table was made wider or narrower.
        @objc private func tableDidChangeWidth(_ notice: Notification) {
            guard let table, !isSettingWidths, table.tableColumns.count == leastWidths.count,
                  table.headerView?.resizedColumn == -1 else {
                return
            }
            fillTheTable(table)
        }

        private func setWidths(_ widths: [Int: CGFloat], of table: NSTableView) {
            isSettingWidths = true
            for (index, width) in widths {
                let column: NSTableColumn = table.tableColumns[index]
                column.maxWidth = max(column.maxWidth, width)
                column.minWidth = min(column.minWidth, width)
                column.width = width
            }
            isSettingWidths = false
        }

        private func tellTheWidths(of table: NSTableView) {
            var chosen: [CGFloat] = []
            for index in table.tableColumns.indices where index > 0 {
                chosen.append(table.tableColumns[index].width)
            }
            widthsChosen(chosen)
        }
    }
}

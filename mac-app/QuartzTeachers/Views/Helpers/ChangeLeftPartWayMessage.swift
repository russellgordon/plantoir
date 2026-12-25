import SwiftUI

/// What the alert says under the title of a change left part way (#1068,
/// drawings 25b and 26b): the ways out, then a line for each row. The one
/// view that shows which pages are done and which are not. It is given their
/// names (`ChangeLeftPartWay.Row.says`), not a finished sentence.
struct ChangeLeftPartWayMessage: View {

    // MARK: - Stored properties

    let change: ChangeLeftPartWay

    // MARK: - Body

    var body: some View {
        Text(change.paragraphsUnderTheTitle.joined(separator: "\n\n"))
    }
}

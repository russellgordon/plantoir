import SwiftUI

/// What the alert says under the title of a change left part way (#1068,
/// drawings 25b and 26b; ruling 223.8): the ways out, then a line for each
/// row, its pages counted. A publish or a hide names its pages, in a table:
/// `ChangeLeftPartWayStep`.
struct ChangeLeftPartWayMessage: View {

    // MARK: - Stored properties

    let change: ChangeLeftPartWay

    // MARK: - Body

    var body: some View {
        Text(change.paragraphsUnderTheTitle.joined(separator: "\n\n"))
    }
}

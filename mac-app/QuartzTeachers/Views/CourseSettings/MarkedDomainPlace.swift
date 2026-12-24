import SwiftUI

extension EnvironmentValues {

    /// Scrolls the settings form; nil where the form is drawn by itself.
    @Entry var settingsFormReader: ScrollViewProxy?
}

/// Brings the custom domain box the banner is about into view (ruling 209.4;
/// `contracts/shared-rules.json` →
/// `savingSettings.customDomainAtTheEndOfAnEdit.advancedOpens`).
///
/// The layout itself says where the row is. While it is wanted and out of
/// view, the form is scrolled to it; the first time it is in view, that is
/// the end of it.
struct MarkedDomainPlace: ViewModifier {

    // MARK: - Types

    /// Where the layout put the row, and whether it is wanted in view.
    nonisolated struct Place: Equatable, Sendable {

        // MARK: - Stored properties

        let isWanted: Bool
        let isInView: Bool

        /// Changes as the form is laid out, so that each move is told.
        let top: CGFloat
    }

    // MARK: - Stored properties

    /// The name the form's own space has.
    nonisolated static let formName: String = "courseSettingsForm"

    let session: CourseSettingsSession?
    let sectionNumber: Int
    let destinationType: String

    @Environment(\.settingsFormReader) var reader: ScrollViewProxy?

    // MARK: - Computed properties

    var rowName: String {
        return "customDomainRow-section\(sectionNumber)-\(destinationType)"
    }

    var isWanted: Bool {
        guard let wanted = session?.domainToBringIntoView else {
            return false
        }
        return wanted.sectionNumber == sectionNumber && wanted.destinationType == destinationType
    }

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .id(rowName)
            .onGeometryChange(for: Place.self) { [isWanted] (row: GeometryProxy) in
                return MarkedDomainPlace.place(of: row, isWanted: isWanted)
            } action: { (place: Place) in
                if !place.isWanted {
                    return
                }
                if place.isInView {
                    session?.nothingToBringIntoView()
                } else {
                    reader?.scrollTo(rowName, anchor: .center)
                }
            }
    }

    // MARK: - Functions

    /// In view: all of the row, or as much of it as the form has room for.
    nonisolated static func place(of row: GeometryProxy, isWanted: Bool) -> Place {
        let frame: CGRect = CGRect(origin: .zero, size: row.size)
        guard isWanted, frame.height > 0, let form = row.bounds(of: .named(formName)) else {
            return Place(isWanted: false, isInView: false, top: 0)
        }
        let shown: CGFloat = min(frame.maxY, form.maxY) - max(frame.minY, form.minY)
        return Place(isWanted: true, isInView: shown >= min(frame.height, form.height) - 1, top: form.minY)
    }
}

import Foundation
@testable import QuartzTeachers

/// Tests read a folder with every item listed unless they name a rule
/// (#899 U4c-5). The app's own readers have no default: each names the
/// rule its tree op's path gives (`UndoTreeListing.Rule.forPlace`).
extension UndoTreeReading {

    // MARK: - Functions

    static func read(at url: URL, keepingContents: Bool = false) -> UndoTreeReading {
        return read(at: url, rule: .everyItem, keepingContents: keepingContents)
    }
}

import AppKit

/// Opens the Help page behind an `NSAlert`'s Help button (#886), which the
/// system draws and places.
///
/// HIG, Alerts ▸ macOS: "Include a Help button that opens your help
/// documentation". A SwiftUI `.alert` cannot carry one.
///
/// An alert does not keep its delegate, so there is one for each page, made
/// once and kept for as long as the app runs: it is there however long an
/// alert stays up, one shown as a window (the update that waits) included.
final class AlertHelp: NSObject, NSAlertDelegate {

    // MARK: - Stored properties

    let page: DialogHelpPage

    private static var kept: [DialogHelpPage: AlertHelp] = [:]

    /// Nil in the app, where the page opens in Help; a test sets it, so that
    /// nothing opens.
    static var pagesAskedFor: HelpPagesAskedFor?

    // MARK: - Initializer

    private init(page: DialogHelpPage) {
        self.page = page
    }

    // MARK: - Functions

    static func opening(_ page: DialogHelpPage) -> AlertHelp {
        if let alreadyMade = kept[page] {
            return alreadyMade
        }
        let made: AlertHelp = AlertHelp(page: page)
        kept[page] = made
        return made
    }

    func alertShowHelp(_ alert: NSAlert) -> Bool {
        if let pagesAskedFor = AlertHelp.pagesAskedFor {
            pagesAskedFor.ids.append(page.rawValue)
        } else {
            PlantoirHelpPage.open(anchor: page.rawValue)
        }
        return true
    }
}

extension NSAlert {

    // MARK: - Functions

    /// Gives this alert the system's Help button, which opens `page`.
    func wearHelp(opening page: DialogHelpPage) {
        showsHelp = true
        delegate = AlertHelp.opening(page)
    }
}

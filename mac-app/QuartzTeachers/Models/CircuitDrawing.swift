import Foundation

/// Where a teacher draws a circuit (#487, ruling 305.2): the page the
/// PREVIEW's own server answers with the simulator students get, and nothing
/// else ever does. No file of it is in the site, so no deploy can hold it.
///
/// The words and the address are `contracts/shared-rules.json` →
/// `circuitFences.drawingPage` and `subjectMenus.layout.drawACircuit`;
/// `CircuitDrawingTests` holds them together.
nonisolated enum CircuitDrawing {

    // MARK: - Stored properties

    /// The Section menu's item. No ellipsis: it asks for nothing first.
    static let menuItem: String = "Draw a Circuit"

    /// The page's path on the preview's server.
    static let address: String = "/plantoir/draw-a-circuit/"

    /// Where a site keeps its own copy of the simulator, which a circuit
    /// opened on a page of the preview runs in.
    static let siteCopy: String = "/static/circuitjs/"

    /// What is said when a circuit's file cannot be written (ruling 313.18),
    /// the message in two paragraphs.
    static let notSavedTitle: String = "The circuit could not be saved."
    static let notSavedMessage: String = "The disk may be full, or you may not be allowed to save in that folder.\n\nTry saving it somewhere else."

    // MARK: - Functions

    /// The drawing page on the server of the preview whose root this is.
    static func page(previewRoot: URL) -> URL? {
        guard var parts = URLComponents(url: previewRoot, resolvingAgainstBaseURL: false) else {
            return nil
        }
        parts.percentEncodedPath = address
        parts.query = nil
        parts.fragment = nil
        return parts.url
    }

    /// Whether this is the drawing page of a preview on this Mac.
    static func isTheDrawingPage(_ page: URL?) -> Bool {
        guard let page, PreviewBrowserHandoff.isThePreviews(page) else {
            return false
        }
        return page.path(percentEncoded: true).hasPrefix(address)
    }

    /// Whether this is the simulator, on the drawing page or in a page of
    /// the preview: the only pages whose files the app saves and opens.
    static func isTheSimulator(_ page: URL?) -> Bool {
        if isTheDrawingPage(page) {
            return true
        }
        guard let page, PreviewBrowserHandoff.isThePreviews(page) else {
            return false
        }
        return page.path(percentEncoded: true).contains(siteCopy)
    }
}

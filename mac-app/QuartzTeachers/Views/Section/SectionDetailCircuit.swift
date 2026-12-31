import SwiftUI

/// A section window's half of Section ▸ Draw a Circuit (#487, ruling 305.2):
/// the preview's own drawing page, in the Website tab, and what is said when
/// a circuit saved from it could not be written.
extension SectionDetailView {

    // MARK: - Functions

    /// Section ▸ Draw a Circuit. Asks again what the menu asked: it may have
    /// been drawn before the preview stopped.
    func drawACircuit() {
        guard previewURL != nil, let previewRoot else {
            return
        }
        selectedTabBinding.wrappedValue = .website
        if previewController.showTheDrawingPage(previewRoot: previewRoot) {
            ActivityTrail.note(
                .openedThePageForDrawingACircuit,
                ActivityTrail.Event.openedThePageForDrawingACircuit.rawValue,
                course: course.code,
                section: sectionNumber
            )
        }
    }

    /// Where the simulator's files are saved and opened from, and what
    /// happens when one cannot be written. Set as the site comes on screen.
    func readyTheCircuitFiles() {
        previewController.circuitFiles.courseFolder = course.directoryURL
        previewController.circuitFiles.whenNotSaved = {
            circuitCouldNotBeSaved = true
        }
    }

    /// The stage that says when a circuit could not be saved.
    func watchingTheCircuitFiles(_ content: some View) -> some View {
        content
            .alert(CircuitDrawing.notSavedTitle, isPresented: $circuitCouldNotBeSaved) {
                Button("OK") {}
            } message: {
                Text(CircuitDrawing.notSavedMessage)
            }
            .alertLook(.circuitNotSaved)
    }
}

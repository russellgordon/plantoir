import Foundation
@testable import QuartzTeachers

extension CourseSettingsView {

    // MARK: - Functions

    /// What the drawn form does as a finished change reaches its settings
    /// (#986), waited for: the change is noticed and written as one step.
    func writeWhatChanged() async {
        let autosave: SettingsAutosave = settingsSession.autosave(for: course)
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
    }
}

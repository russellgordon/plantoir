import SwiftUI

/// The one group of section settings in Course Settings (#986): a "Settings
/// for" pop-up button that chooses a section, a small preview of every
/// section's website, then the chosen section's settings.
struct ChosenSectionSettingsView: View {

    // MARK: - Stored properties

    let configuration: CourseConfiguration

    /// Keeps the choice while the Planning tab is showing.
    @Bindable var session: CourseSettingsSession

    /// The course's settings file: another one is another course.
    let settingsFile: URL

    // MARK: - Computed properties

    /// The group's heading, and the pop-up button under it.
    var heading: some View {
        VStack(alignment: .leading, spacing: 8) {
            FormSectionHeader(CourseSettingsWording.sectionSettingsHeader)
            HStack(spacing: 10) {
                Text(CourseSettingsWording.settingsForLabel)
                    .font(.body.weight(.semibold))
                    .foregroundStyle(.primary)
                    // The button beside it has these words as its own name.
                    .accessibilityHidden(true)
                Picker(CourseSettingsWording.settingsForLabel, selection: sectionBinding) {
                    ForEach(configuration.sectionNumbers, id: \.self) { sectionNumber in
                        Text("Section \(sectionNumber)").tag(sectionNumber)
                    }
                }
                .pickerStyle(.menu)
                .labelsHidden()
                .fixedSize()
                .accessibilityIdentifier("settingsForSection")
            }
            sectionPreviews
        }
        .textCase(nil)
        .padding(.bottom, 4)
    }

    /// A small preview of every section's website, between the pop-up button
    /// and the settings.
    var sectionPreviews: some View {
        SectionPreviewRow(configuration: configuration, chosenSection: sectionBinding)
    }

    /// The pop-up button's choice, always one of the course's sections.
    var sectionBinding: Binding<Int> {
        return Binding(
            get: { session.sectionToShow(among: configuration.sectionNumbers) ?? 0 },
            set: { newSection in
                session.nothingToBringIntoView()
                session.chosenSection = newSection
            }
        )
    }

    /// The section shown, as a list of one, or none for a course without
    /// sections: `ForEach` makes new controls when the section changes, so no
    /// field carries what was typed for one section over to another.
    var sectionsShown: [Int] {
        if let section = session.sectionToShow(among: configuration.sectionNumbers) {
            return [section]
        }
        return []
    }

    // MARK: - Body

    var body: some View {
        if !configuration.sectionNumbers.isEmpty {
            Section {
                ForEach(sectionsShown, id: \.self) { sectionNumber in
                    SectionSettingsView(
                        configuration: configuration,
                        sectionNumber: sectionNumber,
                        settingsFile: settingsFile,
                        showsAdvanced: $session.showsAdvancedSectionSettings,
                        session: session
                    )
                }
            } header: {
                heading
            }
            .onChange(of: configuration.sectionNumbers, initial: true) { (_: [Int], sectionNumbers: [Int]) in
                session.settleChosenSection(among: sectionNumbers)
            }
            .onChange(of: sectionsShown, initial: true) { (_: [Int], shown: [Int]) in
                for sectionNumber in shown {
                    session.sectionIsShown(sectionNumber, of: configuration)
                }
            }
        }
    }
}

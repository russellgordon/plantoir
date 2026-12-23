import SwiftUI

/// The previews of every section, side by side (#986). Each is a button that
/// chooses its section, as the "Settings for" pop-up button does. When they do
/// not all fit, the row scrolls sideways by itself.
struct SectionPreviewRow: View {

    // MARK: - Stored properties

    let configuration: CourseConfiguration

    @Binding var chosenSection: Int

    /// The preview the keyboard is on.
    @FocusState private var focusedSection: Int?

    // MARK: - Body

    var body: some View {
        ScrollViewReader { reader in
            ScrollView(.horizontal) {
                HStack(alignment: .top, spacing: 8) {
                    ForEach(configuration.sectionNumbers, id: \.self) { sectionNumber in
                        Button {
                            chosenSection = sectionNumber
                        } label: {
                            SectionPreviewThumbnail(
                                look: SectionPreviewLook(configuration: configuration, sectionNumber: sectionNumber)
                            )
                        }
                        .buttonStyle(SectionPreviewButtonStyle(
                            name: "Section \(sectionNumber)", isChosen: sectionNumber == chosenSection
                        ))
                        .focused($focusedSection, equals: sectionNumber)
                        .accessibilityLabel(Text("Section \(sectionNumber)"))
                        .accessibilityAddTraits(sectionNumber == chosenSection ? .isSelected : [])
                        .accessibilityIdentifier("sectionPreview-section\(sectionNumber)")
                        // Room for the chosen one's frame, which is outside
                        // the likeness and is brought into view with it.
                        .padding(4)
                        .id(sectionNumber)
                    }
                }
            }
            // The likenesses, not that room, line up with the heading.
            .padding(.horizontal, -4)
            // No anchor: the row moves only as far as it must.
            .onChange(of: chosenSection, initial: true) { (_: Int, newSection: Int) in
                reader.scrollTo(newSection)
            }
            .onChange(of: focusedSection) { (_: Int?, newSection: Int?) in
                if let newSection {
                    reader.scrollTo(newSection)
                }
            }
        }
    }
}

/// A likeness with its section's name under it. The chosen one has a frame
/// and a filled name, in the colours the Finder marks a chosen icon with.
struct SectionPreviewButtonStyle: ButtonStyle {

    // MARK: - Stored properties

    let name: String
    let isChosen: Bool

    // MARK: - Computed properties

    var outline: RoundedRectangle {
        return RoundedRectangle(cornerRadius: SectionPreviewThumbnail.cornerRadius)
    }

    // MARK: - Functions

    func makeBody(configuration: Configuration) -> some View {
        VStack(spacing: 7) {
            configuration.label
                .overlay {
                    outline.strokeBorder(.separator)
                }
                .overlay {
                    if isChosen {
                        RoundedRectangle(cornerRadius: SectionPreviewThumbnail.cornerRadius + 3)
                            .strokeBorder(Color(nsColor: .selectedContentBackgroundColor), lineWidth: 3)
                            .padding(-3)
                    }
                }
            Text(name)
                .font(.body.weight(isChosen ? .semibold : .regular))
                .foregroundStyle(isChosen ? Color(nsColor: .alternateSelectedControlTextColor) : Color.primary)
                .padding(.horizontal, 11)
                .padding(.vertical, 2)
                .background {
                    if isChosen {
                        Capsule().fill(Color(nsColor: .selectedContentBackgroundColor))
                    }
                }
        }
        .opacity(configuration.isPressed ? 0.7 : 1)
        .contentShape(Rectangle())
    }
}

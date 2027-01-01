import SwiftUI

/// A folder a course remembers: its trail, Choose… beside it, and what is
/// said under it. The deploy folder's row (#986) and the materials folder's
/// (#1257) are both this one.
struct ChosenFolderRow: View {

    // MARK: - Stored properties

    let label: String

    let path: String

    let trail: DeployFolderRow.Trail

    /// What is wrong with the folder, or nil for the caption.
    let line: String?

    let caption: String

    let chooseIdentifier: String
    let trailIdentifier: String
    let problemIdentifier: String

    /// Whether Choose… is greyed.
    var chooseWaits: Bool = false

    let choose: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            LabeledContent(label) {
                HStack {
                    if trail != .none {
                        FinderPathBarView(
                            folderURL: URL(fileURLWithPath: path.trimmingCharacters(in: .whitespaces)),
                            lastCrumbIsQuestioned: trail == .questioned,
                            identifier: trailIdentifier
                        )
                        // A form greys a row's value; this is the working
                        // folder's trail, drawn as it is there.
                        .foregroundStyle(Color.primary)
                    }
                    Button("Choose…") {
                        choose()
                    }
                    .disabled(chooseWaits)
                    .accessibilityIdentifier(chooseIdentifier)
                }
            }
            if let line {
                Text(line)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier(problemIdentifier)
            } else {
                ExampleCaption(caption)
            }
        }
        .onChange(of: path, initial: true) { _, newPath in
            DeployFolderLooks.shared.look(atFolder: newPath)
        }
        .modifier(LooksAgainAtDeployFolders {
            DeployFolderLooks.shared.look(atFolder: path)
        })
    }
}

import AppKit
import SwiftUI

/// Course Settings' "Curriculum connections" (#1070, rulings 92, 93, 94 and
/// 238.5): two radio buttons, under them while they are greyed the one line
/// that says why, and a picture of what each gives. Pressing the other button
/// changes the whole course at once.
/// `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseSettings`.
struct CurriculumConnectionsView: View {

    // MARK: - Types

    /// What the pictures are read from: they are read again when it changes.
    struct ReadFrom: Equatable {

        // MARK: - Stored properties

        let courseDirectory: URL
        let curriculumFolders: [String]
        let sharedFolders: [String]

        /// Moves each time the window is come back to: a page may have been
        /// written in Obsidian meanwhile.
        let timesComeBackTo: Int
    }

    // MARK: - Stored properties

    let choice: CurriculumConnectionChoice

    let timesComeBackTo: Int

    /// The expectations in the pictures; empty until they have been read.
    @State var expectations: [CurriculumConnectionExample.Expectation] = []

    @State var isShowingTheInformation: Bool = false

    /// Between the two buttons and between the two pictures, so each picture
    /// stands under its own button.
    static let spaceBetween: CGFloat = 12

    // MARK: - Computed properties

    var readFrom: ReadFrom {
        return ReadFrom(
            courseDirectory: choice.course.directoryURL,
            curriculumFolders: CurriculumFolderRule.declaredFolders(of: choice.course.configuration),
            sharedFolders: choice.course.configuration.sharedFolders,
            timesComeBackTo: timesComeBackTo
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text(CourseSettingsWording.connectionsLabel)
                    .font(.headline)
                Button(CourseSettingsWording.connectionsLabel, systemImage: "info.circle") {
                    isShowingTheInformation = true
                }
                .labelStyle(.iconOnly)
                .foregroundStyle(.secondary)
                .buttonStyle(.borderless)
                .accessibilityIdentifier("curriculumConnectionsInformation")
                .popover(isPresented: $isShowingTheInformation, arrowEdge: .bottom) {
                    ExplanationPopoverText(reason: CourseSettingsWording.connectionsInformation)
                }
            }

            CurriculumConnectionButtons(chosen: choice.chosen, choose: choose)
                .disabled(choice.isGreyed)

            // Beside what it is about, as under the Unit word's button.
            if let whyGreyed = choice.whyGreyed {
                Text(whyGreyed)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("curriculumConnectionsWait")
            }

            // Only to look at: the buttons say the same in words.
            HStack(alignment: .top, spacing: CurriculumConnectionsView.spaceBetween) {
                CurriculumConnectionPicture(
                    form: .listed, isChosen: choice.chosen == .listed, expectations: expectations
                )
                CurriculumConnectionPicture(
                    form: .folded, isChosen: choice.chosen == .folded, expectations: expectations
                )
            }
            .allowsHitTesting(false)
            .accessibilityHidden(true)
        }
        .padding(.vertical, 4)
        .task(id: readFrom) {
            let read: [CurriculumConnectionExample.Expectation] =
                await CurriculumConnectionExample.shown(for: choice.course)
            if !Task.isCancelled {
                expectations = read
            }
        }
    }

    // MARK: - Functions

    /// A press on a button. What stopped the change is said by the course's
    /// page (`CourseDetailContent`); one left part way that can no longer be
    /// found is on the trail alone, and the button goes back.
    func choose(_ form: CurriculumConnectionForm) {
        Task {
            try? await choice.choose(form)
        }
    }
}

/// The two radio buttons, side by side and each as wide as the picture under
/// it. AppKit's own, in one group: SwiftUI's radio group cannot give each
/// button half of the width, and two groups of one would each be read as a
/// choice of its own.
struct CurriculumConnectionButtons: NSViewRepresentable {

    // MARK: - Stored properties

    let chosen: CurriculumConnectionForm

    let choose: (CurriculumConnectionForm) -> Void

    // MARK: - Functions

    func makeNSView(context: Context) -> NSStackView {
        let group: NSStackView = NSStackView()
        group.orientation = .horizontal
        group.distribution = .fillEqually
        group.spacing = CurriculumConnectionsView.spaceBetween
        group.setAccessibilityElement(true)
        group.setAccessibilityRole(.radioGroup)
        group.setAccessibilityLabel(CourseSettingsWording.connectionsLabel)
        group.setAccessibilityIdentifier("curriculumConnections")
        for form in CurriculumConnectionForm.allCases {
            let button: NSButton = NSButton(
                radioButtonWithTitle: CourseSettingsWording.connectionsButton(form),
                target: context.coordinator, action: #selector(Coordinator.pressed(_:))
            )
            button.identifier = NSUserInterfaceItemIdentifier(form.rawValue)
            button.setAccessibilityIdentifier("curriculumConnections-" + form.rawValue)
            group.addArrangedSubview(button)
        }
        return group
    }

    func updateNSView(_ group: NSStackView, context: Context) {
        context.coordinator.choose = choose
        for view in group.arrangedSubviews {
            if let button = view as? NSButton {
                button.state = button.identifier?.rawValue == chosen.rawValue ? .on : .off
                button.isEnabled = context.environment.isEnabled
            }
        }
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: NSStackView, context: Context) -> CGSize? {
        let needed: NSSize = nsView.fittingSize
        return CGSize(width: max(proposal.width ?? needed.width, needed.width), height: needed.height)
    }

    func makeCoordinator() -> Coordinator {
        return Coordinator(choose: choose)
    }

    // MARK: - Types

    final class Coordinator: NSObject {

        // MARK: - Stored properties

        var choose: (CurriculumConnectionForm) -> Void

        // MARK: - Initializer

        init(choose: @escaping (CurriculumConnectionForm) -> Void) {
            self.choose = choose
        }

        // MARK: - Functions

        @objc func pressed(_ button: NSButton) {
            if let name = button.identifier?.rawValue, let form = CurriculumConnectionForm(rawValue: name) {
                choose(form)
            }
        }
    }
}

/// What a page's Curriculum connection looks like in one form (page twenty,
/// question 2): the expectations under their heading, or the box as a student
/// first finds it, closed.
struct CurriculumConnectionPicture: View {

    // MARK: - Stored properties

    let form: CurriculumConnectionForm

    let isChosen: Bool

    let expectations: [CurriculumConnectionExample.Expectation]

    @Environment(\.colorScheme) var colorScheme: ColorScheme

    // MARK: - Computed properties

    /// The words a page has over its connection, in both forms.
    var title: String {
        return String(CurriculumConnectionForm.heading.dropFirst("## ".count))
    }

    /// The box's colours, as drawn.
    var boxInk: Color {
        return colorScheme == .dark
            ? Color(red: 0.53, green: 0.72, blue: 0.95) : Color(red: 0.04, green: 0.33, blue: 0.66)
    }

    var boxFill: Color {
        return colorScheme == .dark
            ? Color(red: 0.11, green: 0.16, blue: 0.22) : Color(red: 0.93, green: 0.96, blue: 0.99)
    }

    var boxEdge: Color {
        return colorScheme == .dark
            ? Color(red: 0.17, green: 0.34, blue: 0.50) : Color(red: 0.62, green: 0.76, blue: 0.92)
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            switch form {
            case .listed:
                Text(title)
                    .font(.callout.bold())
                ForEach(expectations) { (expectation: CurriculumConnectionExample.Expectation) in
                    VStack(alignment: .leading, spacing: 0) {
                        Text(expectation.code)
                            .bold()
                        Text(expectation.text)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            case .folded:
                HStack(spacing: 4) {
                    Image(systemName: "info.circle")
                    Text(title)
                    Spacer(minLength: 0)
                    Image(systemName: "chevron.right")
                }
                .bold()
                .foregroundStyle(boxInk)
                .padding(.vertical, 6)
                .padding(.horizontal, 7)
                .background(boxFill, in: .rect(cornerRadius: 4))
                .overlay {
                    RoundedRectangle(cornerRadius: 4)
                        .strokeBorder(boxEdge, lineWidth: 1)
                }
            }
        }
        .font(.subheadline)
        .padding(10)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color(nsColor: .textBackgroundColor), in: .rect(cornerRadius: 7))
        .overlay {
            RoundedRectangle(cornerRadius: 7)
                .strokeBorder(
                    isChosen ? Color.accentColor : Color(nsColor: .separatorColor), lineWidth: isChosen ? 3 : 1
                )
        }
    }
}

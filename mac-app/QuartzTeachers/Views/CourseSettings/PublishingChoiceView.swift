import AppKit
import SwiftUI

/// The deploy destination(s) — Netlify, Cloudflare Pages, or a folder on
/// this Mac — used by both Course Settings and the new-course wizard, so
/// the two offer exactly the same behaviour and wording.
///
/// One is always the PRIMARY (the picker at the top); a teacher may also
/// switch on any of the other known types as ADDITIONAL destinations, for
/// redundancy against one host having a bad day. Deploying sends your website to
/// every configured destination in one action — this view only decides
/// which destinations are configured, not how deploying uses them.
struct PublishingChoiceView: View {

    // MARK: - Stored properties

    @Binding var deployTarget: String
    @Binding var deployFolderPath: String

    /// Every OTHER destination this course also publishes to, beyond the
    /// primary above — see `CourseConfiguration.additionalDeployTargets`.
    @Binding var additionalDeployTargets: [CourseConfiguration.AdditionalDeployTarget]

    /// Whether Cloudflare Pages has the quiet Account row under it (#1129):
    /// in Course Settings, never in the new-course window.
    let showsTheAccountRow: Bool

    /// The folder chooser, for the primary folder and the additional one.
    @State var folderChoice: DeployFolderChoice = DeployFolderChoice()

    // MARK: - Computed properties

    /// The menu's choice. Choosing a folder with none set opens the chooser;
    /// the menu shows the folder entry while it is open, and Cancel puts it
    /// back with nothing changed (#986).
    var shownTargetBinding: Binding<String> {
        return Binding(
            get: {
                if folderChoice.asking == .primary {
                    return "local_folder"
                }
                return deployTarget
            },
            set: { newTarget in
                if newTarget == "local_folder" && deployFolderPath.trimmingCharacters(in: .whitespaces).isEmpty {
                    folderChoice.choose(for: .primary)
                } else {
                    deployTarget = newTarget
                }
            }
        )
    }

    /// The additional destinations' types, in the order they were added.
    var additionalTypes: [String] {
        var result: [String] = []
        for target in additionalDeployTargets {
            result.append(target.type)
        }
        return result
    }

    /// Every place the course deploys to, the first destination first.
    var deployTypes: [String] {
        return [deployTarget] + additionalTypes
    }

    /// Whether Netlify's note is shown (#668) — wherever Netlify is
    /// configured, primary or additional.
    var showsNetlifyNote: Bool {
        return PublishingDestinations.showsNetlifyNote(primary: deployTarget, additional: additionalTypes)
    }

    /// Whether GitHub Pages' line is shown (#669): wherever GitHub Pages is
    /// configured, primary or additional.
    var showsGitHubPagesCaption: Bool {
        return PublishingDestinations.showsGitHubPagesCaption(primary: deployTarget, additional: additionalTypes)
    }

    /// What is wrong with the chosen folder, or nil when nothing is.
    /// Checks the PRIMARY folder only — an additional folder target's
    /// problem is shown inline beside its own field instead.
    var folderProblem: String? {
        if deployTarget != "local_folder" {
            return nil
        }
        return CourseConfiguration.deployFolderProblem(forPath: deployFolderPath)
    }

    /// True when Cloudflare is configured as an ADDITIONAL destination.
    /// Never true at the same time as `deployTarget == "cloudflare_pages"`
    /// — the picker's own `onChange` below keeps the two from disagreeing.
    var hasAdditionalCloudflare: Bool {
        for target in additionalDeployTargets where target.type == "cloudflare_pages" {
            return true
        }
        return false
    }

    /// True when a local folder is configured as an ADDITIONAL destination.
    var hasAdditionalLocalFolder: Bool {
        for target in additionalDeployTargets where target.type == "local_folder" {
            return true
        }
        return false
    }

    /// The other destination types this course could ALSO publish to —
    /// every known type except whichever one is currently primary.
    var availableAdditionalDeployTargetTypes: [String] {
        var result: [String] = []
        for type in CourseConfiguration.knownDeployTargetTypes where type != deployTarget {
            result.append(type)
        }
        return result
    }

    /// The additional local-folder target's folder, or empty with none.
    var additionalFolderPath: String {
        for target in additionalDeployTargets where target.type == "local_folder" {
            return target.path
        }
        return ""
    }

    /// What is wrong with the additional local-folder target's path, or
    /// nil when nothing is (or it isn't configured).
    var additionalFolderProblem: String? {
        if !hasAdditionalLocalFolder {
            return nil
        }
        return CourseConfiguration.deployFolderProblem(forPath: additionalFolderPath)
    }

    /// Anything that must be put right before this course can be saved.
    var problem: String? {
        if let folderProblem {
            return folderProblem
        }
        return additionalFolderProblem
    }

    // MARK: - Body

    var body: some View {
        Picker("Deploy to", selection: shownTargetBinding) {
            ForEach(CourseConfiguration.knownDeployTargetTypes, id: \.self) { type in
                Text(PublishingChoiceView.label(forDeployTargetType: type)).tag(type)
            }
        }
        .accessibilityIdentifier("deployTargetPicker")
        .onChange(of: deployTarget) { _, newValue in
            // Keeps the WIZARD's plain @State consistent live on screen —
            // it has no CourseConfiguration to route through until the
            // course is actually created, so this view enforces the same
            // rule `CourseConfiguration.deployTarget`'s setter enforces
            // for Course Settings, which binds straight to the model.
            additionalDeployTargets = CourseConfiguration.pruningAdditionalTargets(
                additionalDeployTargets, ofType: newValue
            )
        }
        .onChange(of: folderChoice.picked) { _, _ in
            takeTheChosenFolder()
        }
        .background(WindowAccessor { window in
            folderChoice.window = window
        })

        if deployTarget == "cloudflare_pages" {
            CloudflareDetailFields(showsTheAccountRow: showsTheAccountRow, deployTypes: deployTypes)
        }

        // Netlify as the primary: the note sits under the picker. As an
        // additional destination it sits under that toggle instead.
        if deployTarget == "netlify" && showsTheAccountRow {
            DeployAccountRow(destination: .netlify, deployTypes: deployTypes)
        }
        if deployTarget == "netlify" && showsNetlifyNote {
            NetlifyNote()
        }

        if deployTarget == "github_pages" {
            GitHubPagesDetailFields(showsTheAccountRow: showsTheAccountRow, deployTypes: deployTypes)
        }

        if deployTarget == "local_folder" {
            LocalFolderDetailFields(
                path: deployFolderPath,
                chooseIdentifier: "deployFolderChooseButton",
                trailIdentifier: "deployFolderTrail",
                problemIdentifier: "deployFolderProblem",
                choose: {
                    folderChoice.choose(for: .primary)
                }
            )
        }

        if !availableAdditionalDeployTargetTypes.isEmpty {
            VStack(alignment: .leading, spacing: 8) {
                Text("Also deploy to, for redundancy")
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                ExampleCaption("Deploying sends your website to every destination switched on here, one after another. If one host is down or having trouble, the others still go out. Most teachers leave this off — it is here for anyone who wants a second copy live.")

                ForEach(availableAdditionalDeployTargetTypes, id: \.self) { type in
                    additionalTargetRow(forType: type)
                }
            }
        }
    }

    /// One row of the additional-targets list: its toggle, and — only
    /// while switched on — the same detail fields the primary destination
    /// would show for that type.
    @ViewBuilder
    func additionalTargetRow(forType type: String) -> some View {
        Toggle(
            PublishingChoiceView.label(forDeployTargetType: type),
            isOn: toggleBinding(forType: type)
        )
        .accessibilityIdentifier("additionalDeployTargetToggle-\(type)")

        if type == "cloudflare_pages" && hasAdditionalCloudflare {
            CloudflareDetailFields(showsTheAccountRow: showsTheAccountRow, deployTypes: deployTypes)
            .padding(.leading, 20)
        }

        if type == "netlify" && deployTarget != "netlify" && showsNetlifyNote && showsTheAccountRow {
            DeployAccountRow(destination: .netlify, deployTypes: deployTypes)
                .padding(.leading, 20)
        }
        if type == "netlify" && deployTarget != "netlify" && showsNetlifyNote {
            NetlifyNote()
                .padding(.leading, 20)
        }

        if type == "github_pages" && deployTarget != "github_pages" && showsGitHubPagesCaption {
            GitHubPagesDetailFields(showsTheAccountRow: showsTheAccountRow, deployTypes: deployTypes)
                .padding(.leading, 20)
        }

        if type == "local_folder" && hasAdditionalLocalFolder {
            LocalFolderDetailFields(
                path: additionalFolderPath,
                chooseIdentifier: "additionalDeployFolderChooseButton",
                trailIdentifier: "additionalDeployFolderTrail",
                problemIdentifier: "additionalDeployFolderProblem",
                choose: {
                    folderChoice.choose(for: .additional)
                }
            )
            .padding(.leading, 20)
        }
    }

    // MARK: - Functions

    /// The label a teacher sees for a destination type — shared by the
    /// primary picker and the additional-targets list, so the two never
    /// describe the same destination in different words.
    static func label(forDeployTargetType type: String) -> String {
        switch type {
        case "netlify":
            return "Netlify"
        case "cloudflare_pages":
            return "Cloudflare Pages"
        case "github_pages":
            return "GitHub Pages"
        case "local_folder":
            return "A folder on this Mac"
        default:
            return type
        }
    }

    /// Writes the folder the chooser answered with. The destination and its
    /// folder are set together, so they are one change.
    func takeTheChosenFolder() {
        guard let picked = folderChoice.take() else {
            return
        }
        switch picked.slot {
        case .primary:
            deployFolderPath = picked.path
            if deployTarget != "local_folder" {
                deployTarget = "local_folder"
            }
        case .additional:
            var targets: [CourseConfiguration.AdditionalDeployTarget] = []
            var replacedOne: Bool = false
            for target in additionalDeployTargets {
                if target.type == "local_folder" {
                    targets.append(CourseConfiguration.AdditionalDeployTarget(type: "local_folder", path: picked.path))
                    replacedOne = true
                } else {
                    targets.append(target)
                }
            }
            if !replacedOne {
                targets.append(CourseConfiguration.AdditionalDeployTarget(type: "local_folder", path: picked.path))
            }
            additionalDeployTargets = targets
        }
    }

    /// A live on/off switch for one additional-target type, backed by the
    /// array binding above.
    func toggleBinding(forType type: String) -> Binding<Bool> {
        return Binding(
            get: {
                if type == "local_folder" && folderChoice.asking == .additional {
                    return true
                }
                for target in additionalDeployTargets where target.type == type {
                    return true
                }
                return false
            },
            set: { isOn in
                // A folder is chosen before the switch counts as on (#986).
                if isOn && type == "local_folder" {
                    folderChoice.choose(for: .additional)
                    return
                }
                var targets: [CourseConfiguration.AdditionalDeployTarget] = []
                for target in additionalDeployTargets where target.type != type {
                    targets.append(target)
                }
                if isOn {
                    targets.append(CourseConfiguration.AdditionalDeployTarget(type: type, path: ""))
                }
                additionalDeployTargets = targets
            }
        )
    }
}

/// What is said under GitHub Pages wherever it is chosen (#669, ruling
/// 303.2): the one grey line and the quiet Account row (Course Settings only).
struct GitHubPagesDetailFields: View {

    // MARK: - Stored properties

    var showsTheAccountRow: Bool = true

    let deployTypes: [String]

    // MARK: - Body

    var body: some View {
        ExampleCaption(PublishingDestinations.githubPagesCaption)
            .accessibilityIdentifier("githubPagesCaption")
        if showsTheAccountRow {
            DeployAccountRow(destination: .github, deployTypes: deployTypes)
        }
    }
}

/// What is said under Cloudflare Pages wherever it is chosen: why it is
/// offered first, the quiet Account row (Course Settings only) and the 25 MB
/// fact.
///
/// The Account ID and the token are the teacher's, not the course's, so they
/// are typed in Plantoir ▸ Settings ▸ Deploying and nowhere else (#457,
/// #1129). A missing one is never said here: Deploy is greyed and its banner
/// says why.
struct CloudflareDetailFields: View {

    // MARK: - Stored properties

    /// See `PublishingChoiceView.showsTheAccountRow`.
    let showsTheAccountRow: Bool

    /// See `DeployAccountRow.deployTypes`.
    let deployTypes: [String]

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            // Why it is offered first (#668), said plainly and without
            // figures.
            ExampleCaption(PublishingDestinations.cloudflareCaption)
                .accessibilityIdentifier("cloudflareCaption")
            if showsTheAccountRow {
                DeployAccountRow(destination: .cloudflare, deployTypes: deployTypes)
            }
            // A fact about this destination that never hides: a teacher
            // should meet it while choosing rather than when a deploy fails
            // halfway through an upload.
            StatusColour.warning.sentence(PublishingDestinations.cloudflareSizeNote)
                .font(.caption)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("cloudflareSizeNote")
        }
    }
}

/// The quiet Account row under Cloudflare Pages and under Netlify in Course
/// Settings (`deployTokens.accountRow`, ruling 154): the label, the info
/// button, whether the service's account is set up, and Open Settings….
struct DeployAccountRow: View {

    // MARK: - Stored properties

    let destination: DeployTokenDestination

    /// Every place the course deploys to, for the words behind the button.
    let deployTypes: [String]

    @State private var isShowingTheExplanation: Bool = false

    @Environment(\.openSettings) private var openSettings

    // MARK: - Computed properties

    /// `DeployAccountWording.rowValue` from what is known now.
    var accountValue: String? {
        return DeployAccountWording.rowValue(
            for: destination,
            accountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens
        )
    }

    var explanation: String {
        return DeployAccountWording.rowExplanation(for: destination, deployTypes: deployTypes)
    }

    // MARK: - Body

    var body: some View {
        HStack {
            Text(DeployAccountWording.rowLabel)
            Button(DeployAccountWording.rowExplanationButton, systemImage: "info.circle") {
                isShowingTheExplanation = true
            }
            .labelStyle(.iconOnly)
            .foregroundStyle(.secondary)
            .buttonStyle(.borderless)
            .accessibilityIdentifier("\(destination.rawValue)AccountExplain")
            .popover(isPresented: $isShowingTheExplanation, arrowEdge: .bottom) {
                ExplanationPopoverText(reason: explanation)
            }
            if let accountValue {
                Text(accountValue)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("\(destination.rawValue)AccountValue")
            }
            Spacer()
            Button(DeployTokenWording.openSettingsButton) {
                SettingsPane.select(.deploying)
                openSettings()
            }
            .accessibilityIdentifier("\(destination.rawValue)AccountOpenSettings")
        }
    }
}

/// What a teacher is told about Netlify's free plan wherever Netlify is
/// chosen (#668): the allowance, that deploys use it up, and that running
/// out pauses every site on the account. No figures — the hosts change them.
private struct NetlifyNote: View {

    // MARK: - Body

    var body: some View {
        HStack(alignment: .firstTextBaseline) {
            Image(systemName: "info.circle")
                .foregroundStyle(.secondary)
                // Decorative: the sentence beside it says it all (#993, D20).
                .accessibilityHidden(true)
            Text(PublishingDestinations.netlifyNote)
                .font(.caption)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("netlifyNote")
    }
}

/// The deploy folder's trail, Choose… beside it, and what is said under it —
/// shared between the primary destination's detail block and an additional
/// local-folder target's. Never a text field (#986).
private struct LocalFolderDetailFields: View {

    // MARK: - Stored properties

    let path: String
    let chooseIdentifier: String
    let trailIdentifier: String
    let problemIdentifier: String
    let choose: () -> Void

    // MARK: - Computed properties

    var shown: DeployFolderRow {
        return DeployFolderLooks.shared.row(forFolder: path)
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            LabeledContent("Folder") {
                HStack {
                    if shown.trail != .none {
                        FinderPathBarView(
                            folderURL: URL(fileURLWithPath: shown.path),
                            lastCrumbIsQuestioned: shown.trail == .questioned,
                            identifier: trailIdentifier
                        )
                        // A form greys a row's value; this is the working
                        // folder's trail, drawn as it is there.
                        .foregroundStyle(Color.primary)
                    }
                    Button("Choose…") {
                        choose()
                    }
                    .accessibilityIdentifier(chooseIdentifier)
                }
            }
            if let line = shown.line {
                Text(line)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier(problemIdentifier)
            } else {
                ExampleCaption("Each section deploys into its own subfolder here — section1, section2 — and only changed files are copied. Upload the folder to your web host however you prefer (e.g. over SFTP). Netlify isn’t involved.")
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

import AppKit
import SwiftUI

/// Plantoir ▸ Settings ▸ Deploying: the Cloudflare Account ID, the one
/// deploying answer that belongs to the teacher rather than to a course
/// (#457 item 4, the HIG sweep — Russell, 2026-10-08: it moves to Settings).
///
/// **Why here.** The ID identifies the PERSON, not the class: one account
/// serves every course that deploys to Cloudflare Pages, and the value was
/// always stored app-wide (`AppSettings.cloudflareAccountID`). But it was
/// EDITED inside one course's settings, so changing it in one course
/// silently changed it for every other — a setting in the wrong place. A
/// course's Deploying section, and the new-course wizard, now show it
/// only whether it is set up, with an Open Settings… button (`CloudflareDetailFields`).
///
/// No data moved: the stored key is the one it always was, so nothing was
/// migrated (the plan's "first non-empty course value wins" found no
/// per-course value to read on either platform).
///
/// **The tokens (#696).** Each destination also shows its saved token:
/// whether one is saved and accepted, when it ends where the service says,
/// Add Token… or Change Token… (checked before it is saved, against this folder's class
/// websites too) and Remove Token. `DeployTokenRows` draws them and
/// `DeployTokenPanel` asks `deploy.sh --token`; the app never reads the
/// token itself. Cloudflare comes first, the one Plantoir recommends, then
/// Netlify (#1129), then GitHub Pages (#669).
///
/// **Stopping (#988).** Above them, whether stopping a running deploy or a
/// share of unit plans asks first (`StopQuestionSettingsSection`).
struct DeployingSettingsView: View {

    // MARK: - Stored properties

    /// True while the "Where do I find this?" instructions are open.
    @State var isShowingAccountHelp: Bool = false

    /// True while the Account ID field itself has the focus: leaving the box
    /// commits what was typed (#899 U4d-7b; the HIG's "Text fields": check
    /// an entry "when people switch to another field").
    @FocusState var accountFieldIsFocused: Bool

    /// The Netlify token's part of the pane (#696).
    @State var netlifyToken: DeployTokenPanel = DeployTokenPanel(destination: .netlify)

    /// The Cloudflare token's part of the pane (#696).
    @State var cloudflareToken: DeployTokenPanel = DeployTokenPanel(destination: .cloudflare)

    /// The GitHub token's part of the pane (#669).
    @State var githubToken: DeployTokenPanel = DeployTokenPanel(destination: .github)

    /// The Settings window this pane is in, so its closing commits what was
    /// typed (#899 eve-a) and no other window's closing does.
    @State var paneWindow: NSWindow?

    // MARK: - Computed properties

    /// What is said of the ID in the box now: while the teacher is still in
    /// it, only what can never be right (`deployTokens.accountIDBox`).
    var accountIDProblem: String? {
        return DeployingSettingsView.problem(
            with: AppSettings.shared.cloudflareAccountID, editHasEnded: !accountFieldIsFocused
        )
    }

    var body: some View {
        @Bindable var settings = AppSettings.shared
        Form {
            // At the top (#988, ruling 4): the way back from "Don't ask
            // again" on "Stop the deploy?" and "Stop this share?".
            StopQuestionSettingsSection(settings: settings)

            Section {
                LabeledContent("Account ID") {
                    TextField("", text: $settings.cloudflareAccountID, prompt: Text("32 letters and digits"))
                        .borderedTextField()
                        .refusedEntry(accountIDProblem)
                        .accessibilityIdentifier("cloudflareAccountField")
                        .focused($accountFieldIsFocused)
                        .onSubmit {
                            commitTheAccountID()
                        }
                        .onChange(of: accountFieldIsFocused) { _, isFocused in
                            if !isFocused {
                                commitTheAccountID()
                            }
                        }
                }
                Button {
                    showAccountHelp()
                } label: {
                    Label("Where do I find this?", systemImage: "safari")
                }
                .buttonStyle(.link)
                .accessibilityIdentifier("cloudflareAccountHelpButton")

                // What is wrong with what was typed. Nothing is said about
                // an EMPTY ID here: a teacher who never deploys to
                // Cloudflare has no reason to fill it in, and the course
                // that needs one says so itself.
                if let problem = accountIDProblem {
                    RefusedEntry.sentence(problem)
                        .font(.caption)
                        .accessibilityIdentifier("cloudflareAccountProblem")
                }

                DeployTokenRows(panel: cloudflareToken)
            } header: {
                Text("Cloudflare Pages")
            }

            Section {
                DeployTokenRows(panel: netlifyToken)
            } header: {
                Text(DeployTokenWording.sectionHeaderNetlify)
            }

            Section {
                DeployTokenRows(panel: githubToken)
            } header: {
                Text("GitHub Pages")
            }
        }
        .formStyle(.grouped)
        .sheet(isPresented: $isShowingAccountHelp) {
            CredentialRequestSheet(
                request: CredentialRequest.cloudflareAccountIDHelp,
                initialAnswer: settings.cloudflareAccountID,
                confirmTitle: "Use This ID",
                onSend: { typed in
                    settings.cloudflareAccountID = typed
                    isShowingAccountHelp = false
                    commitTheAccountID()
                },
                onCancel: {
                    isShowingAccountHelp = false
                }
            )
        }
        // Each token is checked when the pane opens: small requests, and
        // the pane is opened on purpose. Never cleared from here.
        .task {
            await DeployingSettingsView.checkAtOnce([cloudflareToken, netlifyToken, githubToken])
        }
        .onDisappear {
            commitTheAccountID()
        }
        // The Settings window closing counts as leaving the box (#899
        // eve-a): its own close is the event, whatever the pane's view does
        // as the window goes. A commit that finds nothing typed changes
        // nothing, so the pane disappearing as well makes no second step.
        .background(WindowAccessor { window in
            paneWindow = window
        })
        .onReceive(NotificationCenter.default.publisher(for: NSWindow.willCloseNotification)) { notification in
            let closingWindow: NSWindow? = notification.object as? NSWindow
            if closingWindow === paneWindow {
                commitTheAccountID()
            }
        }
        // `.contain` BEFORE the identifier (#353): without it SwiftUI puts
        // the container's identifier on every element inside it.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("deployingSettings")
    }

    // MARK: - Functions

    /// The problem with a typed ID, or nil — nil for an empty one, which is
    /// not wrong on this pane (see the body).
    static func problem(with accountID: String, editHasEnded: Bool) -> String? {
        let typed: String = accountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if typed.isEmpty || CourseConfiguration.cloudflareAccountProblem(forID: typed) == nil {
            return nil
        }
        if editHasEnded || hasACharacterNoAccountIDHas(typed) {
            return accountIDSentence
        }
        return nil
    }

    static let accountIDSentence: String = "An Account ID is 32 letters and digits."

    /// Whether anything in it is neither a letter nor a digit.
    private static func hasACharacterNoAccountIDHas(_ typed: String) -> Bool {
        for character in typed {
            if !character.isASCII || !(character.isLetter || character.isNumber) {
                return true
            }
        }
        return false
    }

    /// The trail line for a change made on this pane, or nil when nothing
    /// changed. NEVER the ID itself: only whether one is now set, cleared,
    /// or not yet a valid ID (`activityTrail.mustRecord` → "Cloudflare
    /// account ID changed in Settings").
    static func trailLine(before: String, after: String) -> String? {
        let was: String = before.trimmingCharacters(in: .whitespacesAndNewlines)
        let now: String = after.trimmingCharacters(in: .whitespacesAndNewlines)
        if was == now {
            return nil
        }
        if now.isEmpty {
            return "Settings ▸ Deploying — the Cloudflare Account ID was cleared"
        }
        if CourseConfiguration.cloudflareAccountProblem(forID: now) != nil {
            return "Settings ▸ Deploying — the Cloudflare Account ID was changed, and is not a valid ID yet"
        }
        return "Settings ▸ Deploying — the Cloudflare Account ID was changed"
    }

    /// Commits the Account ID typed since the last commit as ONE step on
    /// the undo list (#899 U4d-7b), writes its trail line, and asks about
    /// the token again. Called at Return, at leaving the box, at the pane
    /// closing, at the Settings window closing (#899 eve-a) and at "Use
    /// This ID"; never while typing.
    func commitTheAccountID() {
        if DeployingSettingsView.commitTheTypedAccountID(in: AppSettings.shared) {
            // The token's check asks about the account, so it is asked again.
            Task { @MainActor in
                await cloudflareToken.check()
            }
        }
    }

    /// Checks every token beside the others, not one after another: offline,
    /// one may take many seconds.
    static func checkAtOnce(_ panels: [DeployTokenPanel]) async {
        await withTaskGroup(of: Void.self) { (checks: inout TaskGroup<Void>) in
            for panel in panels {
                checks.addTask {
                    await panel.check()
                }
            }
        }
    }

    /// The one commit of a typed Account ID, for the pane and for a quit
    /// going ahead (`AppDelegate.storeWhatSettingsStillHolds`, #899 eve-a):
    /// ONE step from the value at the last commit, then the trail line for
    /// what that commit changed. True when a line was written.
    ///
    /// The line comes only from the commit's own change (#899 U4d-78fix):
    /// a visit changes nothing, and an Undo or a Redo of the ID with the
    /// pane open is shown in the box by `AppSettings` without being a
    /// change the teacher made here, so it is never credited to Settings.
    @MainActor
    @discardableResult
    static func commitTheTypedAccountID(in settings: AppSettings) -> Bool {
        if let change = settings.commitCloudflareAccountID() {
            if let line = DeployingSettingsView.trailLine(before: change.before, after: change.after) {
                ActivityTrail.note(.cloudflareAccountIDChangedInSettings, line)
                return true
            }
        }
        return false
    }

    /// Opens the instructions for finding an Account ID — recorded, as it
    /// was in a course's settings: a teacher who had to go looking is the
    /// teacher whose first deploy is about to need it. What they type is
    /// never recorded.
    func showAccountHelp() {
        ActivityTrail.note(.askedForACredential, "opened the instructions for finding a Cloudflare Account ID")
        isShowingAccountHelp = true
    }
}

/// Which pane Plantoir ▸ Settings shows, remembered, so a course's Open
/// Settings… button can ask for Deploying before the window opens.
nonisolated enum SettingsPane: String, CaseIterable, Sendable {

    /// What is about all of Plantoir: whether tips are shown (#851).
    case general
    case assistant
    /// Where Preview opens (#504).
    case preview
    /// Obsidian's add-ons for diagrams and graphs (#495).
    case obsidian
    case deploying
    /// How much space backups may use (#1063).
    case backups
    /// Claude Code, Codex and GitHub Copilot, set up from inside Plantoir (#855).
    case otherAssistants

    // MARK: - Stored properties

    static let storageKey: String = "settingsPane"

    // MARK: - Computed properties

    /// How wide this pane is, and so how wide the Settings window is while
    /// it shows (#1028). Chosen by measuring each pane from 500 to 660
    /// points wide: Obsidian and Other Assistants are as wide as it takes
    /// for their first sentence not to leave a word or two on a line of its
    /// own, and Assistant is as wide as it takes for the size of either
    /// download to stay on the line that offers it.
    /// Every pane button fits in the narrowest.
    var width: CGFloat {
        switch self {
        case .general:
            return 540
        case .assistant:
            return 650
        case .preview:
            return 540
        case .obsidian:
            return 580
        case .deploying:
            return 540
        case .backups:
            return 540
        case .otherAssistants:
            return 560
        }
    }

    /// The Help page this pane's Help button opens (#886, ruling 274.2), by
    /// the "settings:" lines of `help/outline.json`; General's is `tips`.
    /// `SettingsHelpButtonTests` holds the two to each other.
    var helpPage: String? {
        switch self {
        case .general:
            return "tips"
        case .assistant:
            return "local-assistant"
        case .preview:
            return "preview"
        case .obsidian:
            return "obsidian-addons"
        case .deploying:
            return DeployTokenWording.helpAnchor
        case .backups:
            return "backups"
        case .otherAssistants:
            return AssistantSetUp.helpAnchor
        }
    }

    // MARK: - Functions

    /// Asks the Settings window to show this pane the next time it is drawn
    /// — and at once, if it is already open (it reads the same key).
    /// A test hands in a store of its own (#1270).
    @MainActor static func select(_ pane: SettingsPane, in store: UserDefaults = PlantoirDefaults.shared) {
        if !PlantoirDefaults.mayChange(store) {
            return
        }
        store.set(pane.rawValue, forKey: SettingsPane.storageKey)
    }
}

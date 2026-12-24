import Foundation

/// What ⌘Q does when Plantoir is in the middle of something.
///
/// **Why there is a question at all.** Until 2026-09-19 the quit path could
/// not find the programs it needed, so quitting did nothing to the website
/// builder and there was nothing to interrupt (issue #220). Making it work
/// means a quit can now genuinely stop a publish — and the one case where
/// that hurts is the one a teacher cannot see happening, so they are asked.
///
/// **What counts as "under way", and what deliberately does not.** A publish
/// recorded in `CourseActivity` does, and so — since issue #232 — does a
/// preview still being BUILT, and since #855 an outside assistant being set
/// up; a preview that is merely OPEN does not, and neither does a download
/// of the local assistant's model. The
/// reason is what each fact can actually tell us.
/// `CourseActivity.activePublishes` is process-wide and lasts exactly as long
/// as the publish, so it means what it says; `activePreviewBuilds` is the same
/// kind of record, kept from the press until the preview's page first answers
/// (or the run ends). A preview's LEASE is held for the whole time a preview
/// is open — it cannot tell a section still building from one that finished
/// twenty minutes ago and is sitting there being looked at. Asking on every
/// lease would mean asking almost every quit, which trains a teacher to
/// dismiss the question before reading it. (`CourseActivity.courseIsBusy`
/// folds leases and publishes together, which is right for greying out a menu
/// item and wrong here; asking it the wrong one of those questions has
/// produced a bug in this app before.) Open previews are not left to their
/// fate either: the quit path stops the app's own previews cleanly on the way
/// out rather than asking about them.
///
/// **What is out of reach, and is therefore never asked about.** A scheduled
/// publish, an assistant driving Plantoir over MCP, and a teacher's own
/// Terminal run are all OTHER processes with their own memory of what they
/// are doing. Nothing here can see them — so nothing here asks about them,
/// and the quit script instead refuses to stop anything while a launcher for
/// the folder is running on this Mac.
@MainActor
enum QuitConfirmation {

    // MARK: - Types

    /// Why the app is being asked to go away.
    enum Reason {
        case theTeacherAskedToQuit
        case theMacIsLoggingOutOrShuttingDown
    }

    /// Why Plantoir closed, for the trail's `app closed` line (#560). Finer
    /// than `Reason`, which only needs to know whether a question may be put
    /// up: the trail says WHICH system quit it was, and whether the app was
    /// quitting to install an update.
    nonisolated enum ClosingReason: Equatable, Sendable {
        case quitByTheTeacher
        case toInstallANewVersion
        case theMacIsLoggingOut
        case theMacIsRestarting
        case theMacIsShuttingDown

        // MARK: - Computed properties

        /// The words on the trail, after "Plantoir closed — ".
        var words: String {
            switch self {
            case .quitByTheTeacher:
                return "quit by the teacher"
            case .toInstallANewVersion:
                return "to install a new version"
            case .theMacIsLoggingOut:
                return "because the Mac is logging out"
            case .theMacIsRestarting:
                return "because the Mac is restarting"
            case .theMacIsShuttingDown:
                return "because the Mac is shutting down"
            }
        }
    }

    /// What the teacher answered.
    enum Choice: String {
        case keepWorking
        case quitAnyway
    }

    /// Everything under way, sorted into what the question tells apart
    /// (#863; every kind since #992, ruling 207).
    struct Kinds {

        // MARK: - Stored properties

        var deploys: [CourseActivity.PublishRecord] = []
        var shares: [String] = []
        var passwordChanges: [String] = []
        var stops: [String] = []
        var previews: [CourseActivity.PreviewBuildRecord] = []
        var copies: [CourseActivity.CopyRecord] = []
        var setUps: [String] = []

        /// Whether one of the shares is past its point of no return: quitting
        /// then does not leave the plans as they were (#992).
        var aShareIsPastTakingBack: Bool = false

        // MARK: - Functions

        /// What this app is in the middle of right now.
        @MainActor
        static func now() -> Kinds {
            var kinds: Kinds = Kinds.of(
                publishes: CourseActivity.publishesAQuitAsksAbout, planWork: CourseActivity.activePlanWork
            )
            kinds.previews = CourseActivity.activePreviewBuilds
            kinds.copies = CourseActivity.copiesAQuitAsksAbout
            kinds.setUps = SetUpsUnderWay.names
            kinds.aShareIsPastTakingBack = PlanShareRunner.anyShareIsPastTakingBack
            return kinds
        }

        /// Sorts `publishes`, reading `planWork` for what each plans run is
        /// doing. A plans run with no record of its own is a share, which is
        /// what every run was before the record existed.
        static func of(
            publishes: [CourseActivity.PublishRecord], planWork: [CourseActivity.PlanWorkRecord]
        ) -> Kinds {
            var kinds: Kinds = Kinds()
            for publish in publishes {
                if publish.sectionNumber != PlanSharing.leaseSection {
                    kinds.deploys.append(publish)
                    continue
                }
                var work: CourseActivity.PlanWork = .sharing
                for record in planWork
                where record.courseCode == publish.courseCode && record.folderPath == publish.folderPath {
                    work = record.work
                }
                switch work {
                case .sharing:
                    kinds.shares.append(publish.courseCode)
                case .changingPassword:
                    kinds.passwordChanges.append(publish.courseCode)
                case .stopping:
                    kinds.stops.append(publish.courseCode)
                }
            }
            return kinds
        }

        /// One kind's words: the one thing's own, how many, or nil for none.
        static func words(one: String, several: String, names: [String]) -> String? {
            if names.count == 1 {
                return one
                    .replacingOccurrences(of: "{course}", with: names[0])
                    .replacingOccurrences(of: "{tool}", with: names[0])
            }
            if names.count > 1 {
                return several.replacingOccurrences(of: "{n}", with: String(names.count))
            }
            return nil
        }

        /// The names each kind goes by, in the order the question gives them.
        private func names(of kind: Kind) -> [String] {
            var names: [String] = []
            switch kind {
            case .deploys:
                for deploy in deploys {
                    names.append(deploy.courseCode)
                }
            case .shares:
                names = shares
            case .passwordChanges:
                names = passwordChanges
            case .stops:
                names = stops
            case .previews:
                for preview in previews {
                    names.append(preview.courseCode)
                }
            case .copies:
                for copy in copies {
                    names.append(copy.displayCode)
                }
            case .setUps:
                names = setUps
            }
            return names
        }

        /// The section of a kind's only deploy or preview.
        private func section(of kind: Kind) -> String {
            if kind == .deploys && deploys.count == 1 {
                return String(deploys[0].sectionNumber)
            }
            if kind == .previews && previews.count == 1 {
                return String(previews[0].sectionNumber)
            }
            return ""
        }

        /// The kinds with anything under way, in the question's order.
        var present: [Kind] {
            var found: [Kind] = []
            for kind in Kind.allCases {
                if !names(of: kind).isEmpty {
                    found.append(kind)
                }
            }
            return found
        }

        /// Everything under way as a teacher reads it, or nil for nothing.
        func phrase() -> String? {
            var parts: [String] = []
            for kind in present {
                let wording: (one: String, several: String) = kind.phrases
                if let part = Kinds.words(one: wording.one, several: wording.several, names: names(of: kind)) {
                    parts.append(part.replacingOccurrences(of: "{section}", with: section(of: kind)))
                }
            }
            return parts.isEmpty ? nil : QuitConfirmation.joined(parts)
        }

        /// The question's title: the one thing's name, or only that Plantoir
        /// is working when rows name each thing.
        func title(about workUnderWay: String) -> String {
            return present.count < 2 ? QuitConfirmation.question(about: workUnderWay) : QuitConfirmation.severalThingsTitle
        }

        /// What a kind's row says quitting does to it.
        private func rowValue(of kind: Kind) -> String {
            if kind == .shares && aShareIsPastTakingBack {
                return QuitConfirmation.shareRowPastTakingBack
            }
            return kind.rowValue
        }

        /// A row for each kind when two or more are under way (rulings 207
        /// and 211.2: the same question at every moment), and nil for the
        /// one-thing form.
        func rows() -> [FactsQuestionRow]? {
            if present.count < 2 {
                return nil
            }
            var rows: [FactsQuestionRow] = []
            for kind in present {
                let wording: (one: String, several: String) = kind.rowLabels
                if let label = Kinds.words(one: wording.one, several: wording.several, names: names(of: kind)) {
                    rows.append(FactsQuestionRow(
                        label: label.replacingOccurrences(of: "{section}", with: section(of: kind)),
                        value: rowValue(of: kind)
                    ))
                }
            }
            return rows
        }

        /// The sentence under the question.
        func message() -> String {
            if present.count > 1 {
                return QuitConfirmation.severalThingsMessage
            }
            if let clause = present.first?.clause {
                return QuitConfirmation.messageOne.replacingOccurrences(of: "{clause}", with: clause)
            }
            if present == [.shares] {
                return aShareIsPastTakingBack ? QuitConfirmation.shareMessagePastTakingBack : QuitConfirmation.shareMessage
            }
            if present == [.setUps] {
                return QuitConfirmation.settingUpMessage
            }
            return QuitConfirmation.explanation(publishing: false)
        }
    }

    /// The kinds of work a quit asks about, in the order they are named.
    enum Kind: CaseIterable {
        case deploys
        case shares
        case passwordChanges
        case stops
        case previews
        case copies
        case setUps

        // MARK: - Computed properties

        /// The words after "Plantoir is still".
        var phrases: (one: String, several: String) {
            switch self {
            case .deploys:
                return (QuitConfirmation.deployingOne, QuitConfirmation.deployingSeveral)
            case .shares:
                return (QuitConfirmation.sharingOne, QuitConfirmation.sharingSeveral)
            case .passwordChanges:
                return (QuitConfirmation.changingPasswordOne, QuitConfirmation.changingPasswordSeveral)
            case .stops:
                return (QuitConfirmation.stoppingOne, QuitConfirmation.stoppingSeveral)
            case .previews:
                return ("building the preview of Section {section} of {course}", "building {n} previews")
            case .copies:
                return ("saving a copy of {course}", "saving {n} copies")
            case .setUps:
                return (QuitConfirmation.settingUpOne, QuitConfirmation.settingUpSeveral)
            }
        }

        /// The row's label when two or more kinds are under way.
        var rowLabels: (one: String, several: String) {
            switch self {
            case .deploys:
                return ("Deploying {course} Section {section}", "Deploying {n} sections")
            case .shares:
                return ("Sharing the {course} unit plans", "Sharing the unit plans of {n} courses")
            case .passwordChanges:
                return ("Changing the {course} password", "Changing the password for the unit plans of {n} courses")
            case .stops:
                return ("Stopping the sharing of the {course} unit plans", "Stopping the sharing of the unit plans of {n} courses")
            case .previews:
                return ("Building the preview of {course} Section {section}", "Building {n} previews")
            case .copies:
                return ("Saving a copy of {course}", "Saving {n} copies")
            case .setUps:
                return ("Setting up {tool}", "Setting up {n} assistants")
            }
        }

        /// What happens to it if the teacher quits.
        var rowValue: String {
            switch self {
            case .deploys:
                return "The class website could be part way updated"
            case .shares:
                return "They stay as they were before this share began"
            case .passwordChanges:
                return "The new password may not be saved yet"
            case .stops:
                return "The address may still work"
            case .previews:
                return "The preview could be left unfinished"
            case .copies:
                return "The copy could be left unfinished"
            case .setUps:
                return "Plantoir finishes it, or takes it away, the next time it opens"
            }
        }

        /// What it could leave part way, for the one-thing form; nil for the
        /// kinds with a sentence of their own.
        var clause: String? {
            switch self {
            case .deploys:
                return QuitConfirmation.deployClause
            case .passwordChanges:
                return QuitConfirmation.passwordClause
            case .stops:
                return QuitConfirmation.stopClause
            case .shares, .previews, .copies, .setUps:
                return nil
            }
        }
    }

    /// One button, and what pressing it means.
    ///
    /// The pair travels together for a reason. `NSAlert` has no notion of
    /// which button means what: it reports `.alertFirstButtonReturn` for
    /// whichever title was added first, so a one-line reorder of two
    /// `addButton` calls would silently swap the MEANINGS and make Keep
    /// Working quit. Keeping the title beside its answer, in one ordered
    /// list that the alert and the test both read, is what stops that being
    /// a one-line change with nothing in its way.
    struct Button {

        // MARK: - Stored properties

        let title: String
        let choice: Choice

        /// The key the button answers: Escape for Cancel, and nothing for
        /// Quit Anyway, so no button is the default (#987).
        let keyEquivalent: String
    }

    // MARK: - Stored properties

    /// The four-character codes macOS sends when the quit is the SYSTEM's
    /// idea rather than the teacher's: log out, restart, shut down, and the
    /// three "are you sure?" variants of the same.
    ///
    /// A modal put up in `applicationShouldTerminate` during a log out blocks
    /// the log out — the Mac sits there until macOS times the app out and
    /// reports it as the one that would not quit. So the question is skipped
    /// entirely and everything is left running instead, which is the same
    /// answer the quit script reaches by itself when it finds work in flight.
    static let systemQuitReasonCodes: [OSType] = [
        OSType(kAELogOut),
        OSType(kAEReallyLogOut),
        OSType(kAEShowRestartDialog),
        OSType(kAERestart),
        OSType(kAEShowShutdownDialog),
        OSType(kAEShutDown)
    ]

    /// What the quit question and its message say about the unit plans'
    /// launcher and about deploys alongside it (#863, Russell 2026-11-13:
    /// sharing gets its own words). Each is a contract key in
    /// `quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.words`, written
    /// with `{course}`, `{section}` and `{n}` so the contract and this app
    /// hold one template. The deploy phrases are the ones the question always
    /// used.
    static let deployingOne: String = "deploying Section {section} of {course}"
    static let deployingSeveral: String = "deploying {n} sections"
    static let sharingOne: String = "sharing the unit plans of {course}"
    static let sharingSeveral: String = "sharing the unit plans of {n} courses"
    static let changingPasswordOne: String = "changing the password for the unit plans of {course}"
    static let changingPasswordSeveral: String = "changing the password for the unit plans of {n} courses"
    static let stoppingOne: String = "stopping the sharing of the unit plans of {course}"
    static let stoppingSeveral: String = "stopping the sharing of the unit plans of {n} courses"

    /// The message for one kind of work that could be left part way.
    static let messageOne: String = "Quitting now could leave it unfinished, with {clause}."

    /// Two or more kinds of work (ruling 207): the title, and the line above
    /// a row for each.
    static let severalThingsTitle: String = "Plantoir is still working."
    static let severalThingsMessage: String = "If you quit now:"

    /// A share alone: Quit Anyway puts it back first
    /// (`PlanShareRunner.putBackEveryShareForAQuit`, #992, ruling 191).
    static let shareMessage: String = PlanSharingWording.quitDuringShareMessage

    /// A share past its point of no return: a quit no longer puts it back,
    /// and the next opening finishes it (rulings 209.12 and 211.2). The
    /// sentence for a share alone, and its row beside other work.
    static let shareMessagePastTakingBack: String = "If you quit now, Plantoir finishes sharing them the next time it opens."
    static let shareRowPastTakingBack: String = "Plantoir finishes it the next time it opens"

    /// How the parts of the question, and of the trail line, are
    /// joined: "A and B", "A, B and C".
    static let listSeparator: String = ", "
    static let lastSeparator: String = " and "

    /// What each kind of work could leave part way, read off what each one
    /// leaves when it stops early (`unitPlanning.share.interruptionCases`,
    /// `changePasswordCases`, `stopSharing`). A share has sentences of its own
    /// (#992); a Change Password sends nothing and may not have saved the
    /// password yet; a Stop Sharing leaves the address answering until it is
    /// done. Neither plans' clause names the class website or its remedy: the
    /// share bar already offers Share Again or Stop Sharing.
    static let deployClause: String = "the class website part way updated"
    static let passwordClause: String = "the new password not saved yet"
    static let stopClause: String = "the plans' address still working"

    /// What the question names for an outside assistant being set up
    /// (#855, Russell 2026-11-13: quitting part way through a set-up asks
    /// first), and the message under it. Contract keys in
    /// `quittingWhileWorkIsUnderWay.whileAnAssistantIsSetUp.words`. Quit
    /// Anyway stops the set-up (`AssistantSetUpCentre.stopEverySetUp`), and
    /// the next launch completes it or takes away what it had added
    /// (`settleInterruptedSetUps`), which is what the message promises.
    static let settingUpOne: String = "setting up {tool}"
    static let settingUpSeveral: String = "setting up {n} assistants"
    static let settingUpMessage: String =
        "Quitting now stops it. The next time Plantoir opens, it finishes the set-up or takes away what it had added."

    /// The button that keeps working (#987, D7). It was "Keep Working", or
    /// "Finish Setting Up" while set-ups were all that was under way (#855).
    /// Alerts: "Always use 'Cancel' to title a button that cancels the
    /// alert's action", and NSAlert gives Escape and Command-Period to the
    /// button titled Cancel; with neither title titled so, Escape had no
    /// button (D7). The choice it makes is still `keepWorking`.
    static let keepWorkingButton: String = "Cancel"
    static let quitAnywayButton: String = "Quit Anyway"

    /// The buttons in the order `NSAlert` is given them, which puts the
    /// first on the trailing side (#987): Quit Anyway trails, and Cancel
    /// leads. Alerts: "Cancel buttons are typically on the leading side of a
    /// row." NO button is the default, so a Return pressed without reading
    /// does nothing: Alerts, "Note that you don't want to make a Cancel
    /// button the default button", and Quit Anyway can leave a deploy part
    /// way (Buttons ▸ Role: "Don't assign the primary role to a button that
    /// performs a destructive action"). Until #987 Keep Working was first
    /// and the default. No default was kept on review (#987, the director's
    /// call, 2026-11-18).
    static let buttonsInOrder: [Button] = [
        Button(title: quitAnywayButton, choice: .quitAnyway, keyEquivalent: ""),
        Button(title: keepWorkingButton, choice: .keepWorking, keyEquivalent: "\u{1b}")
    ]

    // MARK: - Functions

    /// What this app is in the middle of, in the words the teacher is shown —
    /// or nil when it is in the middle of nothing.
    ///
    /// **Reads its own facts, and that is the point.** It used to be handed
    /// `CourseActivity.activePublishes` by the delegate, which left the one
    /// decision worth pinning — publishes count, previews do not — outside
    /// anything a test could reach: the contract's "a preview is open" case
    /// passed for every implementation, and swapping `activePublishes` for
    /// `courseIsBusy` at the call site left the whole suite green. Now the
    /// choice of source is inside the function the contract cases run.
    static func workUnderWay() -> String? {
        return Kinds.now().phrase()
    }

    /// The same decision with every fact handed in, for a test that wants to
    /// build them rather than install them.
    ///
    /// `previews` is taken and deliberately NOT used — a parameter that
    /// exists to say so out loud. A lease is held for as long as a preview is
    /// OPEN, so it cannot tell a section still building from one that
    /// finished twenty minutes ago; asking on every lease would mean asking
    /// almost every quit. A preview still being BUILT is its own fact,
    /// `previewBuilds`, and that one counts.
    ///
    /// Every kind is named, deploys first. Until ruling 207 a publish hid a
    /// preview, a copy or a set-up beside it; now each has its own row, and
    /// the trail names them all.
    static func workUnderWay(
        publishes: [CourseActivity.PublishRecord],
        previews: [PreviewLeases.Lease],
        previewBuilds: [CourseActivity.PreviewBuildRecord] = [],
        copies: [CourseActivity.CopyRecord] = [],
        planWork: [CourseActivity.PlanWorkRecord] = [],
        setUps: [String] = []
    ) -> String? {
        _ = previews
        // A run of the unit plans' launcher is held as a publish under
        // section 0, and is named for what it is doing, never counted as a
        // section being deployed (#863).
        var kinds: Kinds = Kinds.of(publishes: publishes, planWork: planWork)
        kinds.previews = previewBuilds
        kinds.copies = copies
        kinds.setUps = setUps
        return kinds.phrase()
    }

    /// Whether to put the question up at all.
    static func shouldAsk(reason: Reason, workUnderWay: String?) -> Bool {
        if reason == .theMacIsLoggingOutOrShuttingDown {
            return false
        }
        return workUnderWay != nil
    }

    /// Which kind of quit a four-character reason code stands for. No code at
    /// all — the ordinary ⌘Q — is the teacher's own.
    static func reason(forQuitReasonCode code: OSType?) -> Reason {
        guard let code else {
            return .theTeacherAskedToQuit
        }
        for systemCode in systemQuitReasonCodes {
            if systemCode == code {
                return .theMacIsLoggingOutOrShuttingDown
            }
        }
        return .theTeacherAskedToQuit
    }

    /// Why this quit is happening, for the `app closed` line (#560).
    ///
    /// The Apple event's quit reason wins, because it is the system saying
    /// so: the same six codes `systemQuitReasonCodes` lists, split three
    /// ways. Then `installingAnUpdate` — true only once the app itself has
    /// handed the installer the teacher's Install (`AppUpdates.isQuittingToInstall`).
    /// Anything else, the Dock's Quit and a scripted quit included, arrives
    /// as the same request ⌘Q makes and is the teacher's.
    static func closingReason(quitReasonCode code: OSType?, installingAnUpdate: Bool) -> ClosingReason {
        if let code {
            if code == OSType(kAELogOut) || code == OSType(kAEReallyLogOut) {
                return .theMacIsLoggingOut
            }
            if code == OSType(kAEShowRestartDialog) || code == OSType(kAERestart) {
                return .theMacIsRestarting
            }
            if code == OSType(kAEShowShutdownDialog) || code == OSType(kAEShutDown) {
                return .theMacIsShuttingDown
            }
        }
        if installingAnUpdate {
            return .toInstallANewVersion
        }
        return .quitByTheTeacher
    }

    /// The question itself.
    static func question(about workUnderWay: String) -> String {
        return "Plantoir is still \(workUnderWay)."
    }

    /// The question's title for whatever is under way right now: what it is,
    /// or only that Plantoir is working when rows name each thing.
    static func title(about workUnderWay: String) -> String {
        return Kinds.now().title(about: workUnderWay)
    }

    /// The rows under it, or nil when one kind of work is under way.
    static func rows() -> [FactsQuestionRow]? {
        return Kinds.now().rows()
    }

    /// Whether the password of a share of unit plans is being changed, so
    /// that quitting may leave the new one not saved.
    static func aPasswordIsChanging() -> Bool {
        return !Kinds.now().passwordChanges.isEmpty
    }

    /// The sentence under it, for whatever is under way right now.
    ///
    /// Reads its own facts for the same reason `workUnderWay()` does: the
    /// delegate asks one question and gets the sentence that belongs to it,
    /// so the question and its explanation are chosen from the same record
    /// at the same moment.
    static func explanation() -> String {
        return Kinds.now().message()
    }

    /// `parts` joined as a teacher reads a list: one alone, two as "A and
    /// B", more as "A, B and C".
    static func joined(_ parts: [String]) -> String {
        if parts.count <= 1 {
            return parts.first ?? ""
        }
        var text: String = ""
        for index in 0..<(parts.count - 1) {
            if index > 0 {
                text += listSeparator
            }
            text += parts[index]
        }
        return text + lastSeparator + parts[parts.count - 1]
    }

    /// The sentence under the question.
    ///
    /// "Could", not "would", and the difference is measured rather than
    /// cautious — in both directions, which is why this comment is long.
    ///
    /// **A publish.** Plantoir does not END the publish: it is a separate
    /// program, and `ScriptRunner.stopEveryLivePreview` deliberately passes it
    /// over. But it is a program writing to a pseudo-terminal the APP owned,
    /// and `deploy.sh` runs under `set -euo pipefail` (line 3), so when the app
    /// goes its next line of output fails and the publish stops there.
    /// Measured 2026-09-19, twice independently: two children of identical
    /// shape orphaned on a dead pty — the plain one ran to the end, the
    /// `set -euo pipefail` one died at its next `echo`, three ticks in.
    ///
    /// So "could leave it unfinished" is the honest sentence, and neither
    /// "would be stopped" nor "carries on" is. What a teacher loses either way
    /// is the watching: the console is gone and a question the publish asks is
    /// asked of nobody.
    ///
    /// **A preview being built (issue #232).** "Could" again, for the same
    /// two-sided reason: a section window's preview is a live preview and the
    /// quit path ends it, but the assistant's own rebuild (`--build-only`) is
    /// passed over like a publish and `preview.sh` has no `set -e`, so it may
    /// well run to its end on the dead terminal — the plain child in the
    /// measurement above. What is true either way is that nothing a student
    /// can see is touched. It deliberately promises nothing about the next
    /// time: nothing starts a preview when a window opens, so "it is built
    /// again next time" would be a promise the app does not keep.
    static func explanation(publishing: Bool) -> String {
        if publishing {
            return "Quitting now could leave it unfinished, with the class website "
                + "part way updated."
        }
        return "Quitting now could leave it unfinished. Nothing on the class "
            + "website changes."
    }

    /// What the button at a given position means — read from the same list
    /// the alert builds itself from, so the two cannot disagree.
    static func choice(atButtonIndex index: Int) -> Choice {
        if index >= 0 && index < buttonsInOrder.count {
            return buttonsInOrder[index].choice
        }
        // An answer nobody recognises is the safe one.
        return .keepWorking
    }

    /// The line the trail gets, whichever way it went.
    static func trailLine(workUnderWay: String, choice: Choice) -> String {
        let answer: String = choice == .quitAnyway
            ? "chose to quit anyway"
            : "chose to keep working"
        return "asked whether to quit while still \(workUnderWay), and the teacher \(answer)"
    }
}

import Foundation

/// The step the share's one sheet shows (unitPlanning.share.oneSheet, #992),
/// worked out from the running share every time and never stored: the launcher
/// sets the pace, and any line it prints ends a question.
nonisolated enum PlanShareSheetStep: Equatable, Sendable {

    // MARK: - Cases

    /// Before anything starts: the last name, for the plans' address (#1019).
    case lastName
    /// The launcher runs and asks nothing, or the share is being put back.
    case working
    /// The launcher asks for the token or the Account ID.
    case credential
    /// The launcher asks for the plans' own username, and the step asks for
    /// the password with it (#1019).
    case usernameAndPassword
    /// "Share these files?", with the two tables.
    case files
    /// "Share without a password?", after the files.
    case passwordQuestion
    /// Any other question the launcher asks.
    case plainQuestion
    /// How the run ended.
    case result
    /// "Share the plans again with the new password?", after a Change Password.
    case newPasswordQuestion

    // MARK: - Types

    /// What the running share says of itself.
    struct Situation: Equatable, Sendable {

        // MARK: - Stored properties

        /// Nothing has started: the last name is asked for first.
        var asksForTheLastName: Bool = false
        /// Until the run, and any putting back after it, is settled.
        var isUnderWay: Bool = false
        /// Cancel was pressed, or things are being put back.
        var isPuttingBack: Bool = false
        var isAwaitingInput: Bool = false
        var asksAboutTheFiles: Bool = false
        var asksForACredential: Bool = false
        var asksForTheUsernameAndPassword: Bool = false
        /// The teacher chose Continue on the files.
        var isAtThePasswordQuestion: Bool = false
        var asksAboutTheNewPassword: Bool = false
    }

    // MARK: - Computed properties

    /// Whether the launcher waits for an answer. Nothing has been sent then,
    /// so Cancel asks nothing first.
    var isAQuestionOfTheLauncher: Bool {
        switch self {
        case .credential, .usernameAndPassword, .files, .passwordQuestion, .plainQuestion:
            return true
        case .lastName, .working, .result, .newPasswordQuestion:
            return false
        }
    }

    // MARK: - Functions

    static func of(_ situation: Situation) -> PlanShareSheetStep {
        if situation.asksForTheLastName {
            return .lastName
        }
        if !situation.isUnderWay {
            return situation.asksAboutTheNewPassword ? .newPasswordQuestion : .result
        }
        if situation.isPuttingBack || !situation.isAwaitingInput {
            return .working
        }
        if situation.asksAboutTheFiles {
            return situation.isAtThePasswordQuestion ? .passwordQuestion : .files
        }
        if situation.asksForTheUsernameAndPassword {
            return .usernameAndPassword
        }
        return situation.asksForACredential ? .credential : .plainQuestion
    }
}

/// How a run of the share's sheet ended (unitPlanning.share.oneSheet.failed).
nonisolated enum PlanShareOutcome: Equatable, Sendable {

    // MARK: - Cases

    case done
    /// What did not happen, when that is so, then why, when Plantoir knows.
    case failed(says: String?, why: String?)
    /// Nothing the sheet should say: it was cancelled or put back, and closes.
    case nothingToTell

    // MARK: - Functions

    /// What did not happen, by what was pressed. `wasShared` is whether the
    /// plans were already shared before the run.
    @MainActor
    static func sentence(for choice: PlanSharing.Choice, wasShared: Bool) -> String {
        switch CourseActivity.PlanWork.of(choice) {
        case .sharing:
            return wasShared ? PlanSharingWording.notSharedAgain : PlanSharingWording.notShared
        case .changingPassword:
            return PlanSharingWording.passwordNotChanged
        case .stopping:
            return PlanSharingWording.stillShared
        }
    }

    /// A run that failed, read from what it printed.
    @MainActor
    static func failure(choice: PlanSharing.Choice, wasShared: Bool, output: String) -> PlanShareOutcome {
        let sentence: String = PlanShareOutcome.sentence(for: choice, wasShared: wasShared)
        if output.contains(PlanSharingWording.notProtectedYet) {
            // They were shared, so nothing says that they were not.
            return .failed(says: nil, why: PlanSharingWording.notProtectedYet)
        }
        if output.contains(PlanSharingWording.addressNotCheckedReason) {
            // They were sent, so a request that failed on the way is not why.
            return .failed(says: sentence, why: PlanSharingWording.addressNotChecked)
        }
        if let refusal = PlanShareOutcome.refusal(in: output) {
            return .failed(says: sentence, why: refusal)
        }
        if PlanShareOutcome.saysCloudflareWasOutOfReach(output) {
            return .failed(says: sentence, why: PlanSharingWording.couldNotReachCloudflare)
        }
        if let explanation = FailureExplainer.explanation(in: output) {
            return .failed(says: sentence, why: explanation)
        }
        if output.contains(PlanSharingWording.stopFailed) {
            return .failed(says: sentence, why: PlanSharingWording.stopFailed)
        }
        return .failed(says: sentence, why: nil)
    }

    /// The contract's sentence for why the plans were refused, when the run
    /// printed one. Read from the sentence itself: the machine line beside it
    /// is hidden from the transcript, and one of these has none.
    @MainActor
    static func refusal(in output: String) -> String? {
        let sentences: [String] = [
            PlanSharingWording.tooLarge,
            PlanSharingWording.noPassword,
            PlanSharingWording.listNotShareable,
            PlanSharingWording.stillSharing,
        ]
        for sentence in sentences {
            if output.contains(sentence) {
                return sentence
            }
        }
        return thingsToFix(in: output)
    }

    /// "…because 4 things in them need fixing first.", as the run printed it.
    /// The things themselves are listed above it, in the details.
    @MainActor
    static func thingsToFix(in output: String) -> String? {
        if output.contains(PlanSharingWording.checkFoundOne) {
            return PlanSharingWording.checkFoundOne
        }
        let parts: [String] = PlanSharingWording.checkFound.components(separatedBy: "{n}")
        guard parts.count == 2,
              let start = output.range(of: parts[0]),
              let end = output.range(of: parts[1], range: start.upperBound..<output.endIndex),
              let count = Int(output[start.upperBound..<end.lowerBound]) else {
            return nil
        }
        return PlanSharingWording.checkFound.replacingOccurrences(of: "{n}", with: String(count))
    }

    /// Whether the run could not reach Cloudflare: the launcher's own check of
    /// the saved token, a name lookup, or a request Python could not make.
    /// `FailureExplainer` words the first for a section's deploy.
    @MainActor
    static func saysCloudflareWasOutOfReach(_ output: String) -> Bool {
        let signs: [String] = [
            "could not reach Cloudflare " + FailureExplainer.savedTokenUnheardMarker,
            "<urlopen error ",
            "getaddrinfo ",
        ]
        for sign in signs {
            if output.contains(sign) {
                return true
            }
        }
        return FailureExplainer.connectionExplanation(in: output) != nil
    }
}

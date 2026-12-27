import Foundation

/// The step the share's one sheet shows (unitPlanning.share.oneSheet, #992),
/// worked out from the running share every time and never stored: the launcher
/// sets the pace, and any line it prints ends a question.
nonisolated enum PlanShareSheetStep: Equatable, Sendable {

    // MARK: - Cases

    /// The launcher runs and asks nothing, or the share is being put back.
    case working
    /// The launcher asks for the token, the Account ID, or the plans' own
    /// username or password.
    case credential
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

        /// Until the run, and any putting back after it, is settled.
        var isUnderWay: Bool = false
        /// Cancel was pressed, or things are being put back.
        var isPuttingBack: Bool = false
        var isAwaitingInput: Bool = false
        var asksAboutTheFiles: Bool = false
        var asksForACredential: Bool = false
        /// The teacher chose Continue on the files.
        var isAtThePasswordQuestion: Bool = false
        var asksAboutTheNewPassword: Bool = false
    }

    // MARK: - Computed properties

    /// Whether the launcher waits for an answer. Nothing has been sent then,
    /// so Cancel asks nothing first.
    var isAQuestionOfTheLauncher: Bool {
        switch self {
        case .credential, .files, .passwordQuestion, .plainQuestion:
            return true
        case .working, .result, .newPasswordQuestion:
            return false
        }
    }

    // MARK: - Functions

    static func of(_ situation: Situation) -> PlanShareSheetStep {
        if !situation.isUnderWay {
            return situation.asksAboutTheNewPassword ? .newPasswordQuestion : .result
        }
        if situation.isPuttingBack || !situation.isAwaitingInput {
            return .working
        }
        if situation.asksAboutTheFiles {
            return situation.isAtThePasswordQuestion ? .passwordQuestion : .files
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
        let explanation: String? = FailureExplainer.explanation(in: output)
        if let explanation, explanation == FailureExplainer.connectionExplanation(in: output) {
            return .failed(says: sentence, why: PlanSharingWording.couldNotReachCloudflare)
        }
        if let explanation {
            return .failed(says: sentence, why: explanation)
        }
        if output.contains(PlanSharingWording.notProtectedYet) {
            // They were shared, so nothing says that they were not.
            return .failed(says: nil, why: PlanSharingWording.notProtectedYet)
        }
        if output.contains(PlanSharingWording.stopFailed) {
            return .failed(says: sentence, why: PlanSharingWording.stopFailed)
        }
        return .failed(says: sentence, why: nil)
    }
}
